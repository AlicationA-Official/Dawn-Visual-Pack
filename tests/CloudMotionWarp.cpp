// Offline D3D12 software test: real pipeline, resources, barriers, dispatch and readback.
// Does not start Unity, open a window or use the player's GPU.
#include "../neural/CloudMotion.cpp"
#include <cstdio>
#include <stdexcept>

static ComPtr<ID3D12Device> device;
static ComPtr<ID3D12CommandQueue> queue;
static ComPtr<ID3D12Fence> fence;
static UINT64 nextFence;
static void require(bool value) { if(!value) throw std::runtime_error("unexpected motion test result"); }

static UINT64 UNITY_INTERFACE_API submit(ID3D12GraphicsCommandList* list,int count,UnityGraphicsD3D12ResourceState* states) {
    if(count) require(count==6 && states[5].current==D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
    ID3D12CommandList* cmds[]={list};
    queue->ExecuteCommandLists(1,cmds);
    check(queue->Signal(fence.Get(),++nextFence));
    return nextFence;
}
static void waitFor(UINT64 f) {
    HANDLE done=CreateEvent(nullptr,FALSE,FALSE,nullptr);
    check(fence->SetEventOnCompletion(f,done));
    require(WaitForSingleObject(done,10000)==WAIT_OBJECT_0);
    CloseHandle(done);
}
static void barrier(ID3D12GraphicsCommandList* list,ID3D12Resource* texture,D3D12_RESOURCE_STATES a,D3D12_RESOURCE_STATES b) {
    D3D12_RESOURCE_BARRIER change{};
    change.Type=D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
    change.Transition={texture,D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES,a,b};
    list->ResourceBarrier(1,&change);
}

static void test(bool direct,float travel) {
    const UINT w=32,h=32;
    Frame f{};
    auto a=f.parameters;
    a[0]=a[5]=a[15]=1; a[10]=2; // ray = (NDC.x,NDC.y,1)
    a[16]=a[21]=a[26]=a[27]=1; // previous clip W = view Z
    a[32]=travel; a[35]=-100; a[36]=200; a[37]=600; a[38]=w; a[39]=h;
    a[44]=direct ? 1.f : 0.f;
    ComPtr<ID3D12CommandAllocator> alloc;
    ComPtr<ID3D12GraphicsCommandList> list;
    check(device->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT,IID_PPV_ARGS(&alloc)));
    check(device->CreateCommandList(0,D3D12_COMMAND_LIST_TYPE_DIRECT,alloc.Get(),nullptr,IID_PPV_ARGS(&list)));
    D3D12_DESCRIPTOR_HEAP_DESC spec{D3D12_DESCRIPTOR_HEAP_TYPE_RTV,6};
    ComPtr<ID3D12DescriptorHeap> heap;
    check(device->CreateDescriptorHeap(&spec,IID_PPV_ARGS(&heap)));
    auto cpu=heap->GetCPUDescriptorHandleForHeapStart();
    ComPtr<ID3D12Resource> r[6],readback;
    D3D12_HEAP_PROPERTIES hp{D3D12_HEAP_TYPE_DEFAULT};
    float zero[4]={}, sky[4]={.0625f,0,1,1}, object[4]={.8f,0,0,0};
    D3D12_RECT aircraft{10,5,13,29},oldWing{25,5,26,29},clearSky{2,0,6,32};
    for(int i=0;i<6;i++) {
        D3D12_RESOURCE_DESC desc{D3D12_RESOURCE_DIMENSION_TEXTURE2D,0,w,h,1,1,format[i],{1,0},D3D12_TEXTURE_LAYOUT_UNKNOWN,D3D12_RESOURCE_FLAG_ALLOW_RENDER_TARGET};
        if(i==5) desc.Flags |= D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS;
        check(device->CreateCommittedResource(&hp,D3D12_HEAP_FLAG_NONE,&desc,D3D12_RESOURCE_STATE_RENDER_TARGET,nullptr,IID_PPV_ARGS(&r[i])));
        f.resources[i]=r[i].Get();
        device->CreateRenderTargetView(f.resources[i],nullptr,cpu);
        list->ClearRenderTargetView(cpu,(i==2 || i==3) ? sky : zero,0,nullptr);
        if(i==2 || i==3) list->ClearRenderTargetView(cpu,zero,1,&clearSky);
        if(i==0 || i==4) list->ClearRenderTargetView(cpu,object,1,i==0 ? &aircraft : &oldWing);
        barrier(list.Get(),f.resources[i],D3D12_RESOURCE_STATE_RENDER_TARGET,
            i==5 ? D3D12_RESOURCE_STATE_UNORDERED_ACCESS : D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
        cpu.ptr+=device->GetDescriptorHandleIncrementSize(D3D12_DESCRIPTOR_HEAP_TYPE_RTV);
    }
    check(list->Close());
    waitFor(submit(list.Get(),0,nullptr));
    auto data=DawnMotionPack(&f);
    require(data!=nullptr);
    execute(eventId,data);
    int count=0,dropped=0;
    check(DawnMotionStats(&count,&dropped));
    require(!dropped && count>0);
    waitFor(nextFence);
    hp.Type=D3D12_HEAP_TYPE_READBACK;
    D3D12_RESOURCE_DESC buffer{D3D12_RESOURCE_DIMENSION_BUFFER,0,h*256,1,1,1,DXGI_FORMAT_UNKNOWN,{1,0},D3D12_TEXTURE_LAYOUT_ROW_MAJOR};
    check(device->CreateCommittedResource(&hp,D3D12_HEAP_FLAG_NONE,&buffer,D3D12_RESOURCE_STATE_COPY_DEST,nullptr,IID_PPV_ARGS(&readback)));
    check(alloc->Reset()); check(list->Reset(alloc.Get(),nullptr));
    barrier(list.Get(),r[5].Get(),D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE,D3D12_RESOURCE_STATE_COPY_SOURCE);
    D3D12_TEXTURE_COPY_LOCATION src{},dst{};
    src.pResource=r[5].Get(); src.Type=D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
    dst.pResource=readback.Get(); dst.Type=D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT;
    dst.PlacedFootprint.Footprint={format[5],w,h,1,256};
    list->CopyTextureRegion(&dst,0,0,0,&src,nullptr);
    check(list->Close()); waitFor(submit(list.Get(),0,nullptr));
    void* pixels=nullptr;
    check(readback->Map(0,nullptr,&pixels));
    auto row=static_cast<unsigned short*>(pixels)+16*128;
    auto vx=[&](int i){return row[2*i];};
    printf("direct=%d travel=%g : clear=%04X edge=%04X plane=%04X cloud=%04X old=%04X\n",direct,travel,vx(4),vx(9),vx(11),vx(16),vx(23));
    require(vx(4)==0 && vx(9)==0 && vx(11)==0 && vx(13)==0);
    if(direct) require(vx(16)==0xac00 && vx(23)==0 && vx(22)==0);
    else if(travel==0) require((vx(16)&0x7fff)<0x0100);
    else require(vx(16)>0x8000 && vx(16)<0xb800);
    readback->Unmap(0,nullptr);
}

int main() {
    try {
        ComPtr<IDXGIFactory4> factory;
        ComPtr<IDXGIAdapter> warp;
        check(CreateDXGIFactory1(IID_PPV_ARGS(&factory)));
        check(factory->EnumWarpAdapter(IID_PPV_ARGS(&warp)));
        check(D3D12CreateDevice(warp.Get(),D3D_FEATURE_LEVEL_11_0,IID_PPV_ARGS(&device)));
        D3D12_COMMAND_QUEUE_DESC desc{};
        check(device->CreateCommandQueue(&desc,IID_PPV_ARGS(&queue)));
        check(device->CreateFence(0,D3D12_FENCE_FLAG_NONE,IID_PPV_ARGS(&fence)));
        IUnityGraphicsD3D12v7 mock{};
        mock.GetDevice=[](){return device.Get();};
        mock.GetFrameFence=[](){return fence.Get();};
        mock.ExecuteCommandList=submit;
        unity=&mock; eventId=12;
        int id;
        require(DawnMotionSetup(240,&id)!=nullptr && id==12 && !DawnMotionSetup(239,&id));
        test(false,0);
        test(false,2);
        test(true,0);
        deviceEvent(kUnityGfxDeviceEventShutdown);
        puts("WARP cloud motion tests passed");
        return 0;
    } catch(HRESULT hr) { printf("D3D error 0x%08X\n",unsigned(hr)); }
    catch(const std::exception& e) { puts(e.what()); }
    return 1;
}
