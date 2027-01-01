using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UIPlus.Hangar;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using Picker = UIPlus.Hangar.WeaponPicker;
using Option = UIPlus.Hangar.WeaponPicker.Option;

namespace DawnVisualPack
{
    // Each picker owns its filters and quantity menu. Preserve stock dropdown
    // indices even when search, favourites and standard mounts reorder the rows.
    internal sealed class HangarArmory : MonoBehaviour
    {
        const int All = -1, Air = 0, Ground = 1, Bomb = 2, Guns = 3, Other = 4, Arad = 5;
        const int IR = 6, Radar = 7, Misc = 8, Free = 9, Glide = 10;
        const float Footer = 86;
        // The stock picker font lacks Chinese glyphs. Keep category names in English.
        static string L(string en,string fr,string ru) => MenuText.Language switch {
            MenuLanguage.Français => fr, MenuLanguage.Русский => ru, _ => en };
        static string Title(int id, bool compact=false) => id switch {
            Air => compact ? "A/A" : "AIR-TO-AIR",
            Ground => compact ? "A/G" : "AIR-TO-GROUND",
            Bomb => "BOMBS",
            Guns => "GUNS",
            Other => compact ? "PODS/OTHER" : "PODS & OTHER",
            Arad => "ARAD",
            IR => "INFRARED",
            Radar => "RADAR",
            Misc => "OTHER",
            Free => "STANDARD BOMBS",
            Glide => "GLIDE BOMBS",
            _ => "ALL"
        };

        internal static int Classify(int parent, string guidance, bool glide, bool antiAir)
        {
            string g = guidance ?? "";
            int split = g.IndexOf('·');
            g = (split < 0 ? g : g.Substring(0,split)).Trim().ToUpperInvariant();
            if (g is "ARAD" or "ARM" or "ANTI-RADIATION") return Arad;
            if (glide) return Glide;
            if (parent == Bomb) return Free;
            if (parent == Air || (parent == Other && antiAir))
                return g switch {
                    "IR" or "IIR" or "INFRARED" => IR,
                    "ARH" or "SARH" or "RADAR" or "MRH" => Radar, _ => Misc };
            return parent;
        }
        internal static int Parent(int id) => id switch { IR or Radar or Misc => Air, Free or Glide => Bomb, _ => id };
        static readonly Regex suffix = new Regex(@"(?:\s+[xX]|\s*×)\s*(\d+)\s*$", RegexOptions.CultureInvariant);
        internal static string Model(string label, int ammo, out int count)
        {
            count = ammo;
            var m = suffix.Match(label);
            if (!m.Success || !int.TryParse(m.Groups[1].Value,out int n) || n<=0) return label.Trim();
            count = n;
            return label.Substring(0,m.Index).Trim();
        }

        sealed class Entry
        {
            public Option option;
            public int leaf, count;
            public string model, identity;
            public List<Entry> choices;
        }
        Picker p;
        float s;
        int sub = All, lastTab = int.MinValue, page, cursor, opened;
        readonly Dictionary<int,Entry> byIndex = new();
        readonly Dictionary<int,int> counts = new();
        readonly List<RectTransform> children = new();
        readonly List<WeaponSelector> slots = new();
        RectTransform footer, slotRow, modal, dialog;
        Entry choosing;
        float viewportTop, barTop;
        bool committing;
        static readonly Color panel = new(.115f,.12f,.125f,1f), idle = new(.22f,.225f,.23f,1f);
        static readonly Color selected = new(.39f,.41f,.42f,1f);
        internal static void Install()
        {
            HangarList.FullWeaponLayout = Full;
            HangarList.WeaponMenu = picker => picker.gameObject.AddComponent<HangarArmory>().Build(picker);
            HangarList.GroupWeapons = (picker,rows) => picker.GetComponent<HangarArmory>().Filter(rows);
            HangarList.SelectMount = (picker,index) => picker.GetComponent<HangarArmory>().Select(index);
            HangarList.QuantityInput = (picker,key) => picker.GetComponent<HangarArmory>().InputMenu((KeyCode)key);
        }

        static void Full(Picker picker)
        {
            var r = picker._root.rect;
            picker._scale = Mathf.Min(picker._scale,r.width/760f);
            float height = Footer*picker._scale;
            picker._panel.anchoredPosition = new Vector2(0,height);
            picker._panel.sizeDelta = new Vector2(r.width,r.height-height);
            picker._panel.GetComponent<Image>().color = new Color(.16f,.165f,.17f,1f);
        }

        void Build(Picker picker)
        {
            p = picker;
            s = p._scale;
            foreach (var option in p._options)
            {
                if (!option.Mount || !option.Category.HasValue) continue;
                var mount = option.Mount;
                var info = mount.info;
                // Detail already begins with GetSeekerType when the prefab has a seeker.
                int leaf = Classify((int)option.Category.Value,option.Detail,info && info.glideBomb,
                    info && info.effectiveness.antiAir > info.effectiveness.antiSurface);
                option.Category = (WeaponCategory)Parent(leaf);
                Register(byIndex,option,leaf,mount.ammo,info ? info.weaponName ?? "" : null);
            }
            Group(byIndex);
            foreach (var item in byIndex.Values)
            {
                var g = item.choices;
                if (g==null || g[0]!=item) continue;
                string amounts = string.Join(" / ",g.Select(x=>"×"+x.count));
                string caption = p._browser ? amounts : CompactDetail(
                    g.Select(x=>(x.count,x.option.Detail,x.option.Mount.mass>0)).ToArray());
                foreach (var e in g)
                {
                    e.option.Name.text = e.model;
                    var row = e.option.Row.GetComponent<HangarWeaponRow>();
                    if (row) row.SetDetail(caption,amounts);
                    else e.option.Info.text = caption;
                }
            }
            void Count(int id) => counts[id] = Total(id)+1;
            foreach (var item in byIndex.Values)
            {
                if (item.choices!=null && item.choices[0]!=item) continue;
                Count(All);
                Count(item.leaf);
                if (Parent(item.leaf)!=item.leaf) Count(Parent(item.leaf));
            }
            float pos = 16*s;
            foreach (int id in new[]{All,Air,Ground,Arad,Bomb,Guns,Other})
                if (id==All || Total(id)>0)
                    p.AddTab(Title(id,!p._browser)+"  "+Total(id),id,ref pos,s);
            p._tab = All;
            if (p._browser) BuildFooter();
            else
            {
                viewportTop = p._scroll.viewport.offsetMax.y;
                barTop = ((RectTransform)p._scroll.verticalScrollbar.transform).offsetMax.y;
            }
        }
        int Total(int id) => counts.TryGetValue(id,out int count) ? count : 0;

        // Stock Detail appends the total rack mass in the player's units.
        // Share only identical stats and keep each mass paired with its count.
        static string CompactDetail((int count,string detail,bool hasMass)[] variants)
        {
            const string sep="  ·  ";
            var parts = new List<string>();
            string common=null;
            foreach (var (count,raw,hasMass) in variants)
            {
                string detail=raw ?? "";
                int cut=hasMass ? detail.LastIndexOf(sep,StringComparison.Ordinal) : -1;
                string stats=!hasMass ? detail : cut<0 ? "" : detail.Substring(0,cut);
                string mass=!hasMass ? "" : cut<0 ? detail : detail.Substring(cut+sep.Length);
                if (common!=null && stats!=common)
                    return string.Join(sep,variants.Select(v=>("×"+v.count+" "+v.detail).TrimEnd()));
                common=stats;
                parts.Add("×"+count+(mass.Length==0 ? "" : " "+mass));
            }
            if (!string.IsNullOrEmpty(common)) parts.Insert(0,common);
            return string.Join(sep,parts);
        }

        static void Register(Dictionary<int,Entry> catalog,Option option,int leaf,int ammo,string identity)
        {
            var model = Model(option.Label,ammo,out int n);
            catalog.Add(option.Index,new Entry { option=option, leaf=leaf, model=model, count=n,
                identity=identity==null ? null : Model(identity,ammo,out _).ToUpperInvariant() });
        }
        static void Group(Dictionary<int,Entry> catalog)
        {
            var groups = new Dictionary<(int,string,string),List<Entry>>();
            foreach (var item in catalog.Values)
            {
                if (item.identity==null || item.count<=0 || item.model.Length==0 || Parent(item.leaf) is Guns or Other) continue;
                var key = (item.leaf,item.model.ToUpperInvariant(),item.identity);
                if (!groups.TryGetValue(key,out var group)) groups[key] = group = new List<Entry>();
                group.Add(item);
            }
            foreach (var group in groups.Values)
            {
                // Equal counts may be different racks or warheads. Never hide such options.
                if (group.Count<2 || group.Select(x=>x.count).Distinct().Count()!=group.Count) continue;
                group.Sort((a,b)=>a.count.CompareTo(b.count));
                foreach (var item in group) item.choices=group;
            }
        }

        void Filter(List<int> indices)
        {
            if (!p._browser && choosing!=null) Cancel();
            if (lastTab!=p._tab) { sub=All; lastTab=p._tab; LayoutTabs(); }
            Refine(byIndex,p._options,indices,sub,p._dropdown.value);
        }
        static void Refine(Dictionary<int,Entry> catalog,List<Option> options,List<int> indices,int sub,int mounted)
        {
            var seen = new Dictionary<List<Entry>,int>();
            int n = 0;
            int Rank(Option o) => o.Index==mounted ? 3 : o.Favourite ? 2 : o.Standard ? 1 : 0;
            for (int i=0;i<indices.Count;i++)
            {
                int index = indices[i];
                var option = options[index];
                if (catalog.TryGetValue(option.Index,out var item))
                {
                    if (sub!=All && sub!=item.leaf) continue;
                    if (item.choices!=null)
                    {
                        if (seen.TryGetValue(item.choices,out int pos))
                        {
                            if (Rank(option)>Rank(options[indices[pos]])) indices[pos]=index;
                            continue;
                        }
                        seen.Add(item.choices,n);
                    }
                }
                indices[n++] = index;
            }
            indices.RemoveRange(n,indices.Count-n);
        }

        static void Remove(RectTransform rt)
        {
            if (!rt) return;
            rt.gameObject.SetActive(false);
            Destroy(rt.gameObject);
        }
        // Distances are in scaled canvas units, measured down from the top.
        static void Box(RectTransform t,float left,float right,float x,float y,float w,float h)
        {
            t.anchorMin=new Vector2(left,1); t.anchorMax=new Vector2(right,1);
            t.pivot=new Vector2(0,1);
            t.sizeDelta=new Vector2(w,h);
            t.anchoredPosition=new Vector2(x,-y);
        }
        RectTransform Paint(Transform parent,string name,Color color)
        {
            var obj = new GameObject(name,typeof(RectTransform),typeof(Image));
            var t = (RectTransform)obj.transform;
            t.SetParent(parent,false);
            obj.GetComponent<Image>().color=color;
            return t;
        }
        static void Fill(RectTransform t,float pad=0)
        {
            t.anchorMin=Vector2.zero;
            t.anchorMax=Vector2.one;
            t.offsetMin=Vector2.one*pad;
            t.offsetMax=-Vector2.one*pad;
        }
        TMP_Text Text(Transform parent,string value,float size,bool bold=false)
        {
            var obj = new GameObject("Caption",typeof(RectTransform),typeof(TextMeshProUGUI));
            obj.transform.SetParent(parent,false);
            var label = obj.GetComponent<TextMeshProUGUI>();
            label.font=p._font.font;
            label.fontSize=size*s;
            label.fontSizeMax=size*s;
            label.fontSizeMin=size*.68f*s;
            label.enableAutoSizing=true;
            label.overflowMode=TextOverflowModes.Ellipsis;
            label.alignment=TextAlignmentOptions.Center;
            label.color=Color.white;
            label.raycastTarget=false;
            label.fontStyle=bold ? FontStyles.Bold : FontStyles.Normal;
            label.text=value;
            Fill(label.rectTransform,3*s);
            return label;
        }
        RectTransform ButtonAt(Transform parent,string label,UnityAction click,bool active=false,bool enabled=true)
        {
            var t=Paint(parent,label,active ? selected : idle);
            var button=t.gameObject.AddComponent<Button>();
            button.targetGraphic=t.GetComponent<Image>();
            button.navigation=new Navigation {mode=Navigation.Mode.None};
            var colors=button.colors;
            colors.highlightedColor=new Color(1.35f,1.35f,1.35f);
            colors.fadeDuration=.07f;
            button.colors=colors;
            button.interactable=enabled;
            button.onClick.AddListener(click);
            var text=Text(t,label,13,active);
            if (!enabled) text.color=Color.gray;
            if (active) Box(Paint(t,"Selected",Color.white),0,1,0,0,0,2*s);
            return t;
        }
        void LayoutTabs()
        {
            foreach (var c in children) Remove(c);
            children.Clear();
            var types = p._tab==Air ? new[]{All,IR,Radar,Misc} : p._tab==Bomb ? new[]{All,Free,Glide} : Array.Empty<int>();
            float y=100*s;
            int i=0;
            var tabs=p._tabs;
            foreach (var (label,line,id) in tabs)
            {
                label.enableAutoSizing=true;
                label.fontSizeMax=12*s;
                label.fontSizeMin=8*s;
                label.overflowMode=TextOverflowModes.Ellipsis;
                if (p._browser)
                {
                    Box(label.rectTransform,0,1,16*s,y,-32*s,34*s);
                    y+=36*s;
                    if (id==p._tab) y+=types.Length*31*s;
                }
                else Box(label.rectTransform,(float)i/tabs.Count,(i+1f)/tabs.Count,0,95*s,0,27*s);
                i++;
            }
            if (!p._browser)
            {
                float extra=types.Length==0 ? 0 : 32*s;
                void Shift(RectTransform t,float top) => t.offsetMax=new Vector2(t.offsetMax.x,top-extra);
                Shift(p._scroll.viewport,viewportTop);
                Shift((RectTransform)p._scroll.verticalScrollbar.transform,barTop);
            }
            for (int j=0;j<types.Length;j++)
            {
                int id=types[j];
                int count=Total(id==All ? p._tab : id);
                var t=ButtonAt(p._browser ? p._categories : p._panel, Title(id)+"  "+count,
                    ()=>{ sub=id; LayoutTabs(); p.Filter(null); },id==sub,count>0);
                children.Add(t);
                if (p._browser)
                {
                    var tab=tabs.First(x=>x.Item3==p._tab).Item1;
                    Box(t,0,1,28*s,-tab.rectTransform.anchoredPosition.y+(36+31*j)*s,-44*s,28*s);
                }
                else Box(t,(float)j/types.Length,(j+1f)/types.Length,3*s,126*s,-6*s,26*s);
            }
        }

        static string Station(WeaponSelector slot)
        {
            var label=Picker.Hardpoint?.GetValue(slot) as TMP_Text;
            return label && !string.IsNullOrWhiteSpace(label.text) ? label.text : slot.name;
        }
        static bool CanUse(TMP_Dropdown d) => d && d.isActiveAndEnabled && d.IsInteractable() && d.options.Count>0;
        void BuildFooter()
        {
            footer=Paint(p._root,"Hardpoints",panel);
            footer.anchorMin=Vector2.zero;
            footer.anchorMax=Vector2.right;
            footer.pivot=Vector2.zero;
            footer.sizeDelta=new Vector2(0,Footer*s);
            footer.anchoredPosition=Vector2.zero;
            Box(Paint(footer,"Rule",p._accent),0,1,0,0,0,s);
            var close=ButtonAt(p._panel,L("CLOSE","FERMER","ЗАКРЫТЬ")+"  [ESC]",()=>p.Close(-1));
            Box(close,1,1,-154*s,7*s,140*s,30*s);
            RefreshFooter(true);
        }
        void RefreshFooter(bool follow)
        {
            Remove(slotRow);
            slotRow=Paint(footer,"Stations",panel);
            Fill(slotRow,5*s);
            slots.Clear();
            var owner=p._selector.GetComponentInParent<LoadoutSelector>();
            if (!owner) owner=PylonMarkers.ObservedLoadout;
            var ordered=owner ? new StockLoadout(owner).Slots : null;
            if ((ordered==null || !ordered.Contains(p._selector)) && p._selector.transform.parent)
                ordered=p._selector.transform.parent.GetComponentsInChildren<WeaponSelector>(true).ToList();
            if (ordered!=null && ordered.Contains(p._selector))
                foreach (var slot in ordered)
                    if (slot && slot.gameObject.activeInHierarchy && StockLoadout.Dropdown(slot)) slots.Add(slot);
            if (!slots.Contains(p._selector)) slots.Add(p._selector);
            int capacity=Mathf.Max(3,Mathf.FloorToInt((p._root.rect.width/s-12)/154f));
            bool pages=slots.Count>capacity;
            if (pages) capacity--;
            if (follow) page=slots.IndexOf(p._selector)/capacity;
            int last=(slots.Count-1)/capacity;
            page=Mathf.Clamp(page,0,last);
            float edge=pages ? 38*s : 0;
            if (pages)
            {
                Box(ButtonAt(slotRow,"<",()=>{page--; RefreshFooter(false);},false,page>0),0,0,0,0,34*s,76*s);
                Box(ButtonAt(slotRow,">",()=>{page++; RefreshFooter(false);},false,page<last),1,1,-34*s,0,34*s,76*s);
            }
            int start=page*capacity;
            int visible=Math.Min(capacity,slots.Count-start);
            float w=(p._root.rect.width-10*s-edge*2)/visible;
            for (int i=0;i<visible;i++)
            {
                var slot=slots[start+i];
                var d=StockLoadout.Dropdown(slot);
                var name=Station(slot);
                string mount=d.value>=0 && d.value<d.options.Count ? d.options[d.value].text : "-";
                bool current=slot==p._selector;
                var cell=ButtonAt(slotRow,name+"\n"+mount,()=>{
                    if (!current && CanUse(d) && slot && StockLoadout.TryOptions(slot,d,out _)) Picker.TryOpen(d);
                },current,CanUse(d));
                Box(cell,0,0,edge+w*i+2*s,1*s,w-4*s,74*s);
            }
        }

        bool Select(int index)
        {
            if (committing) return false;
            if (choosing!=null) return true;
            if (byIndex.TryGetValue(index,out var e) && e.choices!=null)
            {
                choosing=e;
                cursor=e.choices.IndexOf(e);
                opened=Time.frameCount;
                p._search.DeactivateInputField();
                UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
                if (!p._browser) p._scroll.StopMovement();
                modal=Paint(p._root,"Choose amount",p._browser ? new Color(0,0,0,.65f) : Color.clear);
                Fill(modal);
                var outside=modal.gameObject.AddComponent<Button>();
                if (!p._browser) outside.navigation=new Navigation {mode=Navigation.Mode.None};
                outside.onClick.AddListener(Cancel);
                DrawChoices();
                return true;
            }
            if (!p._browser) return false;
            Apply(index);
            return true;
        }
        void Apply(int index)
        {
            var d=p._dropdown;
            if (!CanUse(d) || !StockLoadout.TryOptions(p._selector,d,out var live) ||
                !live.Any(x=>x.Item1==index && p._options.Any(o=>o.Index==index && o.Mount==x.Item2)))
            {
                p.Close(-1);
                return;
            }
            if (!p._browser)
            {
                committing=true;
                try { p.Close(index); }
                finally { committing=false; }
                return;
            }
            // Keep the full browser open while the game's own handler applies
            // symmetry, inventory, cost and mutually exclusive slot constraints.
            if (d.value!=index) d.value=index;
            if (!p || Picker.Current!=p) return;
            if (!CanUse(d)) { p.Close(-1); return; }
            if (live.Count!=p._options.Count || !StockLoadout.TryOptions(p._selector,d,out var updated) ||
                !live.SequenceEqual(updated))
            {
                if (!Picker.TryOpen(d) && p && Picker.Current==p) p.Close(-1);
                return;
            }
            p._detailOption=null;
            p.Filter(p._options.Find(o=>o.Index==d.value));
            RefreshFooter(true);
        }
        const int PerPage=6;
        // All coordinates below are relative to the top left of the canvas.
        static (float x,float y) ChoicePosition(float width,float height,float panelRight,
            float rowTop,float rowHeight,float w,float h,float gap)
        {
            float x=panelRight+gap;
            float y=rowTop+(rowHeight-h)*.5f;
            if (x+w>width-gap)
            {
                // Against the right edge, open just below or above the row
                // so the quantity/weight pairs remain readable.
                x=panelRight-w-gap;
                y=rowTop+rowHeight+gap;
                if (y+h>height-gap) y=rowTop-h-gap;
            }
            return (Math.Max(gap,Math.Min(x,width-w-gap)),Math.Max(gap,Math.Min(y,height-h-gap)));
        }
        void DrawCompactChoices(int start,int count)
        {
            var row=choosing.option.Row;
            var root=p._root;
            var bounds=root.rect;
            float top=bounds.yMax-root.InverseTransformPoint(row.TransformPoint(row.rect.max)).y;
            float right=p._panel.anchoredPosition.x+p._panel.rect.width;
            bool pages=choosing.choices.Count>PerPage;
            float w=88*s, h=(6+count*32+(pages ? 30 : 0))*s;
            var (x,y)=ChoicePosition(bounds.width,bounds.height,right,top,row.rect.height,w,h,5*s);
            dialog=Paint(modal,"Quantities",panel);
            Box(dialog,0,0,x,y,w,h);
            for (int i=0;i<count;i++)
            {
                int pos=start+i;
                var choice=choosing.choices[pos];
                var button=ButtonAt(dialog,"×"+choice.count,()=>Confirm(pos),pos==cursor);
                Box(button,0,1,4*s,(4+i*32)*s,-8*s,30*s);
            }
            if (!pages) return;
            Box(ButtonAt(dialog,"<",()=>Move(-PerPage),false,start>0),0,.5f,4*s,h-32*s,-5*s,28*s);
            Box(ButtonAt(dialog,">",()=>Move(PerPage),false,start+count<choosing.choices.Count),
                .5f,1,s,h-32*s,-5*s,28*s);
        }
        void DrawChoices()
        {
            Remove(dialog);
            var items=choosing.choices;
            int start=cursor/PerPage*PerPage;
            int count=Math.Min(PerPage,items.Count-start);
            if (!p._browser) { DrawCompactChoices(start,count); return; }
            float w=Mathf.Min(460*s,p._root.rect.width-32*s);
            dialog=Paint(modal,"Amounts",panel);
            dialog.anchorMin=dialog.anchorMax=dialog.pivot=new Vector2(.5f,.5f);
            dialog.sizeDelta=new Vector2(w,(118+count*48)*s);
            dialog.anchoredPosition=Vector2.zero;
            var heading=Text(dialog,choosing.model,19,true);
            Box(heading.rectTransform,0,1,12*s,8*s,-24*s,30*s);
            var hint=Text(dialog,L("SELECT QUANTITY","QUANTITÉ","КОЛИЧЕСТВО"),12);
            Box(hint.rectTransform,0,1,12*s,38*s,-24*s,20*s);
            for (int i=0;i<count;i++)
            {
                int pos=start+i;
                var choice=items[pos];
                string label="×"+choice.count+"     "+choice.option.Detail;
                if (choice.option.Index==p._dropdown.value) label+="   "+L("MOUNTED","MONTÉ","ВЫБРАНО");
                var row=ButtonAt(dialog,label,()=>Confirm(pos),pos==cursor);
                Box(row,0,1,14*s,(64+i*48)*s,-28*s,43*s);
            }
            float bottom=(70+count*48)*s;
            Box(ButtonAt(dialog,L("BACK","RETOUR","НАЗАД"),Cancel),.25f,.75f,0,bottom,0,34*s);
            if (items.Count>PerPage)
            {
                Box(ButtonAt(dialog,"<",()=>Move(-PerPage),false,start>0),0,.25f,14*s,bottom,-20*s,34*s);
                Box(ButtonAt(dialog,">",()=>Move(PerPage),false,start+count<items.Count),.75f,1,6*s,bottom,-20*s,34*s);
            }
        }
        void Move(int delta)
        {
            cursor=Mathf.Clamp(cursor+delta,0,choosing.choices.Count-1);
            DrawChoices();
        }
        void Cancel()
        {
            choosing=null;
            Remove(modal);
            dialog=modal=null;
        }
        void Confirm(int pos)
        {
            int index=choosing.choices[pos].option.Index;
            Cancel();
            Apply(index);
        }
        bool InputMenu(KeyCode key)
        {
            if (choosing==null) return false;
            if (Time.frameCount==opened) return true;
            if (key==KeyCode.Escape) { Picker._escapeHeld=true; Cancel(); }
            else if (key==KeyCode.UpArrow) Move(-1);
            else if (key==KeyCode.DownArrow) Move(1);
            else if (key==KeyCode.Return || key==KeyCode.KeypadEnter) Confirm(cursor);
            return true;
        }
    }
}
