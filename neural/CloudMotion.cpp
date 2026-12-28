// Standalone Unity rendering event, submitted immediately before the existing
// DLSS bridge. No swap-chain hooks, no changes to the bridge ABI.
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <d3d12.h>
#include <dxgi1_4.h>
#include <wrl/client.h>
#include <atomic>
#include <memory>
#include "IUnityInterface.h"
#include "IUnityGraphics.h"
#include "IUnityGraphicsD3D12.h"
#include "MotionBytecode.h"

using Microsoft::WRL::ComPtr;
namespace {
struct Frame {
    float parameters[48];
    ID3D12Resource* resources[6];
};
static_assert(sizeof(Frame) == 240 && offsetof(Frame, resources)==192);
struct Packet {
    Frame frame;
    ComPtr<ID3D12Resource> keep[6];
    explicit Packet(const Frame& f) : frame(f) {
        for(int i=0;i<6;i++) keep[i]=f.resources[i];
    }
};
struct Slot {
    ComPtr<ID3D12CommandAllocator> allocator;
    ComPtr<ID3D12GraphicsCommandList> list;
    ComPtr<ID3D12DescriptorHeap> heap;
    std::unique_ptr<Packet> packet;
    UINT64 fence=0;
};
IUnityGraphics* graphics;
IUnityGraphicsD3D12v7* unity;
int eventId=-1;
std::atomic<int> issued{0}, skipped{0}, failure{0};
ComPtr<ID3D12RootSignature> root;
ComPtr<ID3D12PipelineState> kernel;
Slot slots[12];

void check(HRESULT h) { if(FAILED(h)) throw h; }
void pipeline(ID3D12Device* device) {
    D3D12_DESCRIPTOR_RANGE ranges[2]={
        { D3D12_DESCRIPTOR_RANGE_TYPE_SRV,5,0,0,0 },
        { D3D12_DESCRIPTOR_RANGE_TYPE_UAV,1,0,0,5 }
    };
    D3D12_ROOT_PARAMETER params[2]{};
    params[0].ParameterType=D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
    params[0].DescriptorTable={2,ranges};
    params[1].ParameterType=D3D12_ROOT_PARAMETER_TYPE_32BIT_CONSTANTS;
    params[1].Constants={0,0,48};
    D3D12_STATIC_SAMPLER_DESC sampler{};
    sampler.Filter=D3D12_FILTER_MIN_MAG_LINEAR_MIP_POINT;
    sampler.AddressU=sampler.AddressV=sampler.AddressW=D3D12_TEXTURE_ADDRESS_MODE_CLAMP;
    sampler.ComparisonFunc=D3D12_COMPARISON_FUNC_ALWAYS;
    sampler.MaxAnisotropy=1;
    D3D12_ROOT_SIGNATURE_DESC desc{2,params,1,&sampler,D3D12_ROOT_SIGNATURE_FLAG_NONE};
    ComPtr<ID3DBlob> data;
    check(D3D12SerializeRootSignature(&desc,D3D_ROOT_SIGNATURE_VERSION_1,&data,nullptr));
    check(device->CreateRootSignature(0,data->GetBufferPointer(),data->GetBufferSize(),IID_PPV_ARGS(&root)));
    D3D12_COMPUTE_PIPELINE_STATE_DESC spec{};
    spec.pRootSignature=root.Get();
    spec.CS={DawnMotionCode,sizeof(DawnMotionCode)};
    check(device->CreateComputePipelineState(&spec,IID_PPV_ARGS(&kernel)));
}

constexpr DXGI_FORMAT format[]={DXGI_FORMAT_R32_FLOAT,DXGI_FORMAT_R16G16_FLOAT,
        DXGI_FORMAT_R16G16B16A16_FLOAT,DXGI_FORMAT_R16G16B16A16_FLOAT,
        DXGI_FORMAT_R32_FLOAT,DXGI_FORMAT_R16G16_FLOAT};
bool valid(const Frame& f) {
    constexpr DXGI_FORMAT typeless[]={DXGI_FORMAT_R32_TYPELESS,DXGI_FORMAT_R16G16_TYPELESS,
        DXGI_FORMAT_R16G16B16A16_TYPELESS,DXGI_FORMAT_R16G16B16A16_TYPELESS,
        DXGI_FORMAT_R32_TYPELESS,DXGI_FORMAT_R16G16_TYPELESS};
    for(int i=0;i<6;i++) {
        const auto d=f.resources[i]->GetDesc();
        if(d.Dimension!=D3D12_RESOURCE_DIMENSION_TEXTURE2D || d.DepthOrArraySize!=1 ||
           d.SampleDesc.Count!=1 || d.MipLevels!=1 || (d.Format!=format[i] && d.Format!=typeless[i])) return false;
        if(i!=2 && i!=3 && (d.Width!=f.parameters[38] || d.Height!=f.parameters[39])) return false;
        if(i==5 && !(d.Flags&D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS)) return false;
        if(i!=5 && ((d.Flags&D3D12_RESOURCE_FLAG_DENY_SHADER_RESOURCE) || f.resources[i]==f.resources[5])) return false;
    }
    return true;
}
void dispatch(std::unique_ptr<Packet> work) {
    auto device=unity->GetDevice();
    auto fence=unity->GetFrameFence();
    if(!device || !fence || !valid(work->frame)) throw HRESULT(E_INVALIDARG);
    if(!kernel) pipeline(device);
    auto complete=fence->GetCompletedValue();
    if(complete==UINT64_MAX) throw HRESULT(DXGI_ERROR_DEVICE_REMOVED);
    Slot* available=nullptr;
    for(auto& s:slots) {
        if(s.fence>complete) continue;
        s.packet.reset();
        if(!available) available=&s;
    }
    if(!available) { ++skipped; return; } // no wait on the render thread
    auto& s=*available;
    if(!s.list) {
        D3D12_DESCRIPTOR_HEAP_DESC views{D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV,6,D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE,0};
        check(device->CreateDescriptorHeap(&views,IID_PPV_ARGS(&s.heap)));
        check(device->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT,IID_PPV_ARGS(&s.allocator)));
        check(device->CreateCommandList(0,D3D12_COMMAND_LIST_TYPE_DIRECT,s.allocator.Get(),kernel.Get(),IID_PPV_ARGS(&s.list)));
    } else {
        check(s.allocator->Reset());
        check(s.list->Reset(s.allocator.Get(),kernel.Get()));
    }
    auto& f=work->frame;
    auto cpu=s.heap->GetCPUDescriptorHandleForHeapStart();
    UINT stride=device->GetDescriptorHandleIncrementSize(D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV);
    UnityGraphicsD3D12ResourceState states[6]{};
    for(int i=0;i<6;i++) {
        auto tex=f.resources[i];
        if(i<5) {
            D3D12_SHADER_RESOURCE_VIEW_DESC srv{};
            srv.Format=format[i];
            srv.Shader4ComponentMapping=D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
            srv.ViewDimension=D3D12_SRV_DIMENSION_TEXTURE2D;
            srv.Texture2D.MipLevels=1;
            device->CreateShaderResourceView(tex,&srv,cpu);
            states[i]={tex,D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE,D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE};
        } else {
            D3D12_UNORDERED_ACCESS_VIEW_DESC uav{};
            uav.Format=format[i];
            uav.ViewDimension=D3D12_UAV_DIMENSION_TEXTURE2D;
            device->CreateUnorderedAccessView(tex,nullptr,&uav,cpu);
            states[i]={tex,D3D12_RESOURCE_STATE_UNORDERED_ACCESS,D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE};
        }
        cpu.ptr+=stride;
    }
    auto list=s.list.Get();
    auto heap=s.heap.Get();
    list->SetDescriptorHeaps(1,&heap);
    list->SetComputeRootSignature(root.Get());
    list->SetComputeRootDescriptorTable(0,heap->GetGPUDescriptorHandleForHeapStart());
    list->SetComputeRoot32BitConstants(1,48,f.parameters,0);
    list->Dispatch((UINT(f.parameters[38])+7)/8,(UINT(f.parameters[39])+7)/8,1);
    D3D12_RESOURCE_BARRIER ready{};
    ready.Type=D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
    ready.Transition={f.resources[5],D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES,
        D3D12_RESOURCE_STATE_UNORDERED_ACCESS,D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE};
    list->ResourceBarrier(1,&ready);
    check(list->Close());
    s.packet=std::move(work);
    s.fence=unity->ExecuteCommandList(list,6,states);
    ++issued;
}
void UNITY_INTERFACE_API execute(int id,void* data) {
    std::unique_ptr<Packet> packet(static_cast<Packet*>(data));
    if(id!=eventId || !packet || !unity || failure.load()!=0) return;
    try { dispatch(std::move(packet)); }
    catch(HRESULT h) { failure.store(int(h)); }
    catch(...) { failure.store(int(E_FAIL)); }
}
void UNITY_INTERFACE_API deviceEvent(UnityGfxDeviceEventType event) {
    if(event==kUnityGfxDeviceEventShutdown || event==kUnityGfxDeviceEventBeforeReset) {
        for(auto& s:slots) s=Slot{};
        kernel.Reset();
        root.Reset();
        failure.store(0);
    }
}
}

#define API extern "C" __declspec(dllexport)
API void UNITY_INTERFACE_API UnityPluginLoad(IUnityInterfaces* api) {
    graphics=api->Get<IUnityGraphics>();
    unity=api->Get<IUnityGraphicsD3D12v7>();
    if(!graphics || !unity || graphics->GetRenderer()!=kUnityGfxRendererD3D12) return;
    eventId=graphics->ReserveEventIDRange(1);
    UnityD3D12PluginEventConfig cfg{kUnityD3D12GraphicsQueueAccess_Allow,
        kUnityD3D12EventConfigFlag_FlushCommandBuffers|kUnityD3D12EventConfigFlag_SyncWorkerThreads,false};
    unity->ConfigureEvent(eventId,&cfg);
    graphics->RegisterDeviceEventCallback(deviceEvent);
}
API void UNITY_INTERFACE_API UnityPluginUnload() {
    if(graphics && eventId>=0) graphics->UnregisterDeviceEventCallback(deviceEvent);
    eventId=-1;
    graphics=nullptr;
    unity=nullptr;
}
API void* DawnMotionSetup(int bytes,int* id) {
    if(!id || bytes!=sizeof(Frame) || eventId<0 || !unity) return nullptr;
    *id=eventId;
    return reinterpret_cast<void*>(&execute);
}
API void* DawnMotionPack(const Frame* frame) {
    if(!frame || failure.load()!=0) return nullptr;
    for(auto tex:frame->resources) if(!tex) return nullptr;
    return new(std::nothrow) Packet(*frame);
}
API void DawnMotionDiscard(void* ptr) { delete static_cast<Packet*>(ptr); }
API int DawnMotionStats(int* count,int* dropped) {
    *count=issued.load();
    *dropped=skipped.load();
    return failure.load();
}
