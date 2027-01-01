using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class HangarEdits
{
    public static void Apply(ModuleDefinition module)
    {
        var list = Type("HangarList");
        var enabled = AddField(list, "FeaturesEnabled", module.TypeSystem.Boolean, true);
        foreach (string getter in new[] { "get_Typing", "get_ConsumesEscape" })
        {
            var method = Method(list, getter);
            foreach (var instruction in method.Body.Instructions)
                if (instruction.Operand is MethodReference invoked && invoked.Name == getter &&
                    invoked.DeclaringType.Name is "LiveryPicker" or "LoadoutPresetPanel")
                {
                    instruction.OpCode = OpCodes.Ldc_I4_0;
                    instruction.Operand = null;
                }
        }

        var dropdown = Type("WeaponDropdownScroll");
        var prefix = Method(dropdown, "Prefix");
        var tryWeapon = prefix.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
            .Single(m => m.Name == "TryOpen" && m.DeclaringType.Name == "WeaponPicker");
        Replace(prefix, il => new[]
        {
            il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Call, tryWeapon),
            il.Create(OpCodes.Ldc_I4_0), il.Create(OpCodes.Ceq), il.Create(OpCodes.Ret)
        });
        foreach (var name in new[] { "get_CustomOpen", "CloseCustomPickers" })
        {
            var method = Method(dropdown, name);
            var instruction = method.Body.Instructions.Single(i =>
                i.Operand is MethodReference called && called.DeclaringType.Name == "LiveryPicker");
            instruction.OpCode = name == "get_CustomOpen" ? OpCodes.Ldc_I4_0 : OpCodes.Nop;
            instruction.Operand = null;
        }

        Method(list, "Stop").IsAssembly = true;
        var startFor = Method(list, "StartFor");
        startFor.IsAssembly = true;
        RequireEnabled(startFor, enabled);
        TrackAircraftInventory(list, Method(Type("HangarInitializePatch"), "Postfix"));
        var markers = Type("PylonMarkers");
        Method(markers, "Release").IsAssembly = true;
        Field(markers, "_active").IsAssembly = true;
        Field(markers, "_selector").IsAssembly = true;
        var installPylons = Method(markers, "Install");
        installPylons.IsAssembly = true;
        RequireEnabled(installPylons, enabled);
        var observedLoadout = AddField(markers, "ObservedLoadout", installPylons.Parameters[0].ParameterType, true);
        var onAssign = Method(markers.NestedTypes.Single(t => t.Name == "OnAssign"), "Postfix");
        var assignIl = onAssign.Body.GetILProcessor();
        Insert(assignIl, onAssign.Body.Instructions[0], assignIl.Create(OpCodes.Ldarg_0),
            assignIl.Create(OpCodes.Stsfld, observedLoadout));
        // Keep typing and navigation local to the original text box. Opening it
        // is done by clicking it, so it adds no search shortcut to the pack.
        Replace(Method(list, "UpdateSearchFocus"), il => new[] { il.Create(OpCodes.Ret) });
        foreach (var type in module.GetTypes().Where(t => t.Namespace == "UIPlus.Hangar"))
        foreach (var method in type.Methods.Where(m => m.HasBody))
        foreach (var instruction in method.Body.Instructions)
            if (instruction.OpCode == OpCodes.Ldstr && Equals(instruction.Operand, "Search aircraft (/ or Ctrl+F)"))
                instruction.Operand = "Search aircraft";

        var grid = Type("CompactHangarGrid");
        DockRankedSidebar(grid);
        FitWeaponPopup(list, Type("WeaponPicker"));
        IsolateMountPreviews(list, Type("WeaponPicker"), markers);

        var movement = Method(grid, "MoveSelection");
        var lerp = movement.Body.Instructions.Single(i => i.Operand is MethodReference m && m.Name == "Lerp");
        var subtract = lerp.Previous;
        var factor = subtract.Previous.Previous.Previous.Previous.Previous;
        if (factor.OpCode != OpCodes.Ldc_R4 || !Equals(factor.Operand, 1f))
            throw new InvalidOperationException("Unexpected aircraft selection animation.");
        Nop(factor.Next, lerp);

        Replace(Method(Type("PylonLayout"), "Damp"),
            il => new[] { il.Create(OpCodes.Ldarg_1), il.Create(OpCodes.Ret) });
        StabilizePylonPlacement(Type("PylonLayout"), markers);

        int transitions = 0;
        foreach (var method in new[] { Method(grid, ".cctor"), Method(Type("WeaponPicker"), "BuildRow") })
        {
            var call = method.Body.Instructions.Single(i => i.Operand is MethodReference m && m.Name == "set_fadeDuration");
            if (call.Previous.OpCode != OpCodes.Ldc_R4)
                throw new InvalidOperationException("Unexpected hangar button transition.");
            call.Previous.Operand = 0f;
            transitions++;
        }

        var accentType = module.GetType("UIPlus.Menu.MenuAccent");
        int green = (int)accentType.Fields.Single(f => f.Name == "Green").Constant;
        int accents = 0;
        foreach (var type in module.GetTypes().Where(t => t.FullName.StartsWith("UIPlus.Hangar.", StringComparison.Ordinal)))
        foreach (var method in type.Methods.Where(m => m.HasBody))
        foreach (var instruction in method.Body.Instructions)
        {
            if (instruction.OpCode == OpCodes.Ldsfld && instruction.Operand is FieldReference field &&
                field.DeclaringType.FullName == "UIPlus.Menu.MenuSettings" && field.Name == "Accent")
            {
                var getter = instruction.Next;
                if (getter.Operand is not MethodReference getValue || getValue.Name != "get_Value" ||
                    getter.Next.Operand is not MethodReference resolve || resolve.Name != "ResolveAccent")
                    throw new InvalidOperationException("Unexpected hangar accent lookup.");
                instruction.OpCode = OpCodes.Ldc_I4;
                instruction.Operand = green;
                Nop(getter, getter.Next);
                accents++;
            }
            else if (instruction.OpCode == OpCodes.Callvirt && instruction.Operand is MethodReference message &&
                message.DeclaringType.FullName == "System.Exception" && message.Name == "get_Message")
            {
                instruction.Operand = new MethodReference("ToString", module.TypeSystem.String, message.DeclaringType) { HasThis = true };
            }
        }
        if (accents != 5)
            throw new InvalidOperationException($"Unexpected hangar accent lookup count: {accents}");
        StyleWeaponPicker(Type("WeaponPicker"), Type("PickerChrome"));
        ExtendWeapons(list, Type("WeaponPicker"), Type("WeaponPickerOptions"), Type("StockLoadout"));
        Console.WriteLine("pre-edit: gray weapon picker, double-width scroll tracks, other hangar accents unchanged");
        Console.WriteLine($"pre-edit: live aircraft layouts, docked rank sidebar, stable pylon labels, and {transitions} disabled button fades");

        TypeDefinition Type(string name) => module.GetType("UIPlus.Hangar." + name)
            ?? throw new InvalidOperationException("Missing UIPlus.Hangar." + name);
    }

    static void ExtendWeapons(TypeDefinition list, TypeDefinition picker, TypeDefinition options, TypeDefinition stock)
    {
        var option = picker.NestedTypes.Single(t => t.Name == "Option");
        option.IsNestedAssembly = true;
        foreach (var f in option.Fields.Where(f=>f.IsPrivate)) f.IsAssembly = true;
        foreach (var name in new[]{"_root","_panel","_scale","_browser","_tabs","_tab","_font","_options",
            "_selector","_dropdown","_scroll","_categories","_escapeHeld","Hardpoint","_detailOption","_accent","_search"})
            Field(picker,name).IsAssembly = true;
        foreach (var name in new[]{"AddTab","Filter","TryOpen","Close","get_Current"})
            Method(picker,name).IsAssembly = true;
        foreach (var name in new[]{".ctor","get_Slots","Dropdown","TryOptions"})
            Method(stock,name).IsAssembly = true;
        var ts = list.Module.TypeSystem;
        var full = AddCallback(list,"FullWeaponLayout",false,picker);
        Replace(Method(picker,"PlaceBrowser"), il => new[]{
            il.Create(OpCodes.Ldsfld,full), il.Create(OpCodes.Ldarg_0),
            il.Create(OpCodes.Callvirt,Invoke(full)), il.Create(OpCodes.Ret) });

        // Build tabs once from the finished options, after rows and search exist.
        var panel = Method(picker,"BuildPanel").Body;
        var afterSearch = panel.Instructions.Single(i=>i.OpCode==OpCodes.Stfld &&
            (i.Operand as FieldReference)?.Name=="_search").Next;
        var endLoop = panel.Instructions.Last(i=>IsCall(i,"AddTab"));
        while (endLoop.OpCode != OpCodes.Blt_S) endLoop = endLoop.Next;
        if (afterSearch.OpCode!=OpCodes.Ldtoken || endLoop.Next.OpCode!=OpCodes.Ldarg_0)
            throw new InvalidOperationException("Unknown weapon tab layout");
        var il = panel.GetILProcessor();
        // Remove the skipped block including its enumerator's finally clause.
        var removed = panel.Instructions.SkipWhile(i=>i!=afterSearch).TakeWhile(i=>i!=endLoop.Next).ToArray();
        foreach (var eh in panel.ExceptionHandlers.Where(e=>removed.Contains(e.TryStart)).ToArray())
            panel.ExceptionHandlers.Remove(eh);
        foreach (var op in removed) il.Remove(op);
        // The full browser has a clickable close button in the hint's place.
        var hint = panel.Instructions.Single(i=>i.OpCode==OpCodes.Ldstr && Equals(i.Operand,"ESC TO CLOSE"));
        Insert(il,hint,il.Create(OpCodes.Ldarg_0),il.Create(OpCodes.Ldfld,Field(picker,"_browser")),
            il.Create(OpCodes.Brfalse,hint),il.Create(OpCodes.Ldstr,""),il.Create(OpCodes.Br,hint.Next));
        var setup = AddCallback(list,"WeaponMenu",false,picker);
        var build = Method(picker,"Build").Body;
        il = build.GetILProcessor();
        Insert(il,build.Instructions.Single(i=>IsCall(i,"BuildPanel")).Next,
            il.Create(OpCodes.Ldsfld,setup),il.Create(OpCodes.Ldarg_0),il.Create(OpCodes.Callvirt,Invoke(setup)));

        var filter = Method(picker,"Filter").Body;
        var store = filter.Instructions.Single(i=>IsCall(i,"Visible")).Next;
        if (store.Operand is not VariableDefinition indices || store.OpCode!=OpCodes.Stloc_S)
            throw new InvalidOperationException("Unknown weapon result list");
        var refine = AddCallback(list,"GroupWeapons",false,picker,indices.VariableType);
        il = filter.GetILProcessor();
        Insert(il,store.Next,il.Create(OpCodes.Ldsfld,refine),il.Create(OpCodes.Ldarg_0),
            il.Create(OpCodes.Ldloc,indices),il.Create(OpCodes.Callvirt,Invoke(refine)));
        var title = Method(options,"Title").Body;
        il = title.GetILProcessor();
        var first = title.Instructions[0];
        Insert(il,first,il.Create(OpCodes.Ldarg_0),il.Create(OpCodes.Ldc_I4_5),il.Create(OpCodes.Bne_Un,first),
            il.Create(OpCodes.Ldstr,"ARAD"),il.Create(OpCodes.Ret));

        var select = AddCallback(list,"SelectMount",true,picker,ts.Int32,ts.Boolean);
        var close = Method(picker,"Close").Body;
        first = close.Instructions[0];
        il = close.GetILProcessor();
        Insert(il,first,il.Create(OpCodes.Ldarg_1),il.Create(OpCodes.Ldc_I4_0),il.Create(OpCodes.Blt,first),
            il.Create(OpCodes.Ldsfld,select),il.Create(OpCodes.Ldarg_0),il.Create(OpCodes.Ldarg_1),
            il.Create(OpCodes.Callvirt,Invoke(select)),il.Create(OpCodes.Brfalse,first),il.Create(OpCodes.Ret));
        var input = AddCallback(list,"QuantityInput",true,picker,ts.Int32,ts.Boolean);
        var update = Method(picker,"Update").Body;
        il = update.GetILProcessor();
        first = update.Instructions.Single(i=>IsCall(i,"get_frameCount"));
        // The validity checks jump directly to this instruction.
        var start = il.Create(OpCodes.Ldsfld,input);
        foreach (var op in update.Instructions.Where(i=>i.Operand==first)) op.Operand = start;
        // Reuse only the picker's own navigation keys, scoped to its open modal.
        var keys = update.Instructions.Where(i=>IsCall(i,"GetKeyDown") &&
            i.Previous.OpCode.Code is Code.Ldc_I4 or Code.Ldc_I4_S &&
            Convert.ToInt32(i.Previous.Operand) is 27 or 13 or 271 or 273 or 274).ToArray();
        if (keys.Length!=5) throw new InvalidOperationException("Unknown picker navigation keys");
        Insert(il,first,start,il.Create(OpCodes.Ldarg_0),il.Create(OpCodes.Ldc_I4_0),il.Create(OpCodes.Callvirt,Invoke(input)),
            il.Create(OpCodes.Brfalse,first));
        foreach (var key in keys)
        {
            int code = Convert.ToInt32(key.Previous.Operand);
            var next = il.Create(OpCodes.Nop);
            Insert(il,first,il.Create(OpCodes.Ldc_I4,code),il.Create(OpCodes.Call,(MethodReference)key.Operand),
                il.Create(OpCodes.Brfalse,next),il.Create(OpCodes.Ldsfld,input),il.Create(OpCodes.Ldarg_0),
                il.Create(OpCodes.Ldc_I4,code),il.Create(OpCodes.Callvirt,Invoke(input)),il.Create(OpCodes.Pop),
                il.Create(OpCodes.Ret),next);
        }
        Insert(il,first,il.Create(OpCodes.Ret));
    }

    static void RequireEnabled(MethodDefinition method, FieldDefinition enabled)
    {
        var first = method.Body.Instructions[0];
        var il = method.Body.GetILProcessor();
        Insert(il, first, il.Create(OpCodes.Ldsfld, enabled), il.Create(OpCodes.Brtrue_S, first), il.Create(OpCodes.Ret));
    }

    static void TrackAircraftInventory(TypeDefinition list, MethodDefinition postfix)
    {
        var inventory = Field(list, "_inventory");
        inventory.IsAssembly = true;
        Field(list, "_style").IsAssembly = true;
        var observedInventory = AddField(list, "ObservedInventory", inventory.FieldType, true);
        var observedPlayer = AddField(list, "ObservedPlayer", Field(list, "_player").FieldType, true);
        // The Bloom and other roster mods can remove or add buttons in a
        // later Initialize postfix. Take no snapshot inside that call chain.
        if (postfix.Body.Instructions.Count(i => IsCall(i, "StartFor")) != 1)
            throw new InvalidOperationException("Unexpected hangar initialization hook.");
        var pending = AddField(list, "InventoryPending", list.Module.TypeSystem.Boolean, true);
        Replace(postfix, il => new[] {
            il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Stsfld, observedInventory),
            il.Create(OpCodes.Ldarg_1), il.Create(OpCodes.Stsfld, observedPlayer),
            il.Create(OpCodes.Ldc_I4_1), il.Create(OpCodes.Stsfld, pending), il.Create(OpCodes.Ret)
        });

        // Preserve the original checks and their short circuiting. Report
        // which prerequisite failed instead of blaming every failure on the grid.
        var build = Method(list, "Build");
        var code = build.Body.Instructions;
        var reason = new VariableDefinition(list.Module.TypeSystem.String);
        build.Body.Variables.Add(reason);
        var body = build.Body.GetILProcessor();
        void ReasonBefore(Instruction at, string message) =>
            Insert(body, at, body.Create(OpCodes.Ldstr, message), body.Create(OpCodes.Stloc, reason));
        ReasonBefore(code.First(i => i.OpCode == OpCodes.Ldsfld &&
            i.Operand is FieldReference f && f.Name == "SelectedType"), "the player or selected aircraft field is unavailable");
        ReasonBefore(code.Single(i => IsCall(i, "SameButtons")), "aircraft buttons changed after the deferred snapshot");
        ReasonBefore(code.Single(i => IsCall(i, "IsStockGrid")), "the final aircraft grid or its button components are incompatible");
        var fallback = code.Single(i => i.OpCode == OpCodes.Ldstr &&
            Equals(i.Operand, "the inventory does not contain the stock aircraft grid"));
        fallback.OpCode = OpCodes.Ldloc;
        fallback.Operand = reason;
        ExpandBranches(build);
    }

    static void StyleWeaponPicker(TypeDefinition picker, TypeDefinition chrome)
    {
        // Pinned UI Plus build. Fail on layout drift instead of editing unrelated colors.
        static void Set(MethodDefinition method, float original, float value)
        {
            var constant = method.Body.Instructions.Single(i =>
                i.OpCode == OpCodes.Ldc_R4 && Equals(i.Operand, original));
            constant.Operand = value;
        }

        // The handle stretches across the raycastable track. Keep the center
        // 10 scaled units from the right edge, inside the existing 18-unit gutter.
        var bar = Method(chrome, "Scrollbar");
        Set(bar, -12f, -14f);
        Set(bar, -8f, -6f);

        // Place returns immediately for the full browser. Reuse the callout's
        // canvas bounds for the wider popup even when opened from a dropdown.
        var place = Method(picker, "Place");
        Set(place, 600f, 760f);
        var guard = place.Body.Instructions.First(i => IsCall(i,"get_HasValue")).Next;
        if (guard.OpCode != OpCodes.Brfalse_S || guard.Next.OpCode != OpCodes.Ldloca_S ||
            guard.Previous.Previous.Operand is not FieldReference anchor || anchor.Name != "_calloutAnchor")
            throw new InvalidOperationException("Unexpected weapon popup size guard.");
        guard.OpCode = OpCodes.Pop;
        guard.Operand = null;

        var panel = Method(picker, "BuildPanel");
        Set(panel, .02f, .18f); // charcoal background, RGB
        Set(panel, .03f, .18f);
        Set(panel, .04f, .18f);
        Set(panel, .95f, .985f); // popup opacity
        Set(panel, .92f, .975f); // browser opacity
        Set(panel, .16f, .22f); // current loadout, distinct from hover

        // Use a local silver accent for the tabs, favorite, selection and handle.
        // The other hangar controls share MenuSettings, so leave that resolver intact.
        var build = Method(picker, "Build");
        var resolve = build.Body.Instructions.Single(i => IsCall(i, "ResolveAccent"));
        if (resolve.Previous.OpCode != OpCodes.Nop || resolve.Previous.Previous.OpCode != OpCodes.Ldc_I4 ||
            resolve.Next.Operand != Field(picker, "_accent"))
            throw new InvalidOperationException("Unexpected weapon accent initialization.");
        var rgb = ((MethodReference)resolve.Operand).Resolve().Body.Instructions
            .Where(i => i.OpCode == OpCodes.Newobj).Select(i => (MethodReference)i.Operand)
            .First(m => m.DeclaringType.FullName == "UnityEngine.Color" && m.Parameters.Count == 3);
        var il = build.Body.GetILProcessor();
        var value = resolve.Previous.Previous;
        value.OpCode = OpCodes.Ldc_R4;
        value.Operand = .76f;
        resolve.Previous.OpCode = OpCodes.Dup;
        Insert(il, resolve, il.Create(OpCodes.Dup));
        resolve.OpCode = OpCodes.Newobj;
        resolve.Operand = rgb;

        // Avoid reintroducing the source dropdown's green tint on idle icons.
        // Hovered and selected icons retain the game's white highlight.
        Replace(Method(picker, "IconTint"), body => new[] {
            body.Create(OpCodes.Ldc_R4, .88f), body.Create(OpCodes.Dup), body.Create(OpCodes.Dup),
            body.Create(OpCodes.Newobj, rgb), body.Create(OpCodes.Ret)
        });
    }

    static void FitWeaponPopup(TypeDefinition list, TypeDefinition picker)
    {
        var row = Method(picker, "BuildRow");
        var option = picker.NestedTypes.Single(t => t.Name == "Option");
        var name = Field(option, "Name");
        var info = Field(option, "Info");
        var fit = AddCallback(list, "FitWeaponPopup", false, name.FieldType, info.FieldType);

        // BuildRow ends with "if (_browser) PlaceCardContents(option)". Only
        // redirect the popup branch, after the original label offsets are set.
        var card = row.Body.Instructions.Single(i => IsCall(i, "PlaceCardContents"));
        var popup = row.Body.Instructions.Single(i =>
            i.OpCode == OpCodes.Ldfld && Equals(i.Operand, Field(picker, "_browser")) &&
            i.Next.Operand == card.Next).Next;
        if (card.Next.OpCode != OpCodes.Ret || popup.OpCode.Code is not (Code.Brfalse_S or Code.Brfalse))
            throw new InvalidOperationException("Unexpected weapon popup layout branch.");
        var il = row.Body.GetILProcessor();
        var start = il.Create(OpCodes.Ldsfld, fit);
        Insert(il, card.Next, il.Create(OpCodes.Ret), start,
            il.Create(OpCodes.Ldarg_1), il.Create(OpCodes.Ldfld, name),
            il.Create(OpCodes.Ldarg_1), il.Create(OpCodes.Ldfld, info),
            il.Create(OpCodes.Callvirt, Invoke(fit)));
        popup.Operand = start;
    }

    static void IsolateMountPreviews(TypeDefinition list, TypeDefinition picker, TypeDefinition markers)
    {
        // Preserve UI Plus's selector and listener checks. Only route the final
        // OnHover(mount) invocation through the preview guard, never OnWeaponSelected.
        var notify = Method(picker, "NotifyHover");
        var invoke = notify.Body.Instructions.Single(i => IsCall(i, "Invoke"));
        var action = ((MethodReference)invoke.Operand).DeclaringType;
        var mount = notify.Parameters[1].ParameterType;
        var load = invoke.Previous;
        if (load.OpCode != OpCodes.Ldarg_1 || action is not GenericInstanceType listener ||
            listener.ElementType.FullName != "System.Action`1" || listener.GenericArguments.Single().FullName != mount.FullName)
            throw new InvalidOperationException("Unexpected stock hover event signature.");
        var preview = AddCallback(list, "DispatchMountPreview", false, action, mount);
        var handler = new VariableDefinition(action);
        notify.Body.Variables.Add(handler);
        var il = notify.Body.GetILProcessor();
        // The null check branches directly to this instruction with the listener on the stack.
        load.OpCode = OpCodes.Stloc;
        load.Operand = handler;
        Insert(il, invoke, il.Create(OpCodes.Ldsfld, preview), il.Create(OpCodes.Ldloc, handler),
            il.Create(OpCodes.Ldarg_1));
        invoke.Operand = Invoke(preview);
        ExpandBranches(notify);

        // RefreshSlots mutates the same Slot when the pilot empties or refills it.
        // Include its previous mount when comparing the hovered slot in Draw.
        var slot = markers.NestedTypes.Single(t => t.Name == "Slot");
        AddField(slot, "PreviewedMount", mount);
        Field(slot, "Mount").IsAssembly = true;
        var same = AddCallback(markers, "SamePreview", true, slot, slot, markers.Module.TypeSystem.Boolean);
        var draw = Method(markers, "Draw");
        var hover = Field(markers, "_hoverInfo");
        var read = draw.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldfld && Equals(i.Operand, hover) &&
            i.Next.Next.OpCode.Code is Code.Beq or Code.Beq_S);
        if (read.Previous.OpCode != OpCodes.Ldarg_0 || read.Next.Operand is not VariableDefinition hovered ||
            hovered.VariableType.FullName != slot.FullName)
            throw new InvalidOperationException("Unexpected pylon hover comparison.");
        var compare = read.Next.Next;
        il = draw.Body.GetILProcessor();
        Insert(il, read.Previous, il.Create(OpCodes.Ldsfld, same));
        Insert(il, compare, il.Create(OpCodes.Callvirt, Invoke(same)));
        compare.OpCode = OpCodes.Brtrue;
        ExpandBranches(draw);
    }

    static void DockRankedSidebar(TypeDefinition grid)
    {
        var panel = Field(grid, "_panel");
        var canvas = Field(grid, "_canvas");
        var container = Field(grid, "_container");
        var dock = AddCallback(grid, "DockSidebar", false, panel.FieldType, canvas.FieldType, container.FieldType);
        var buildSide = Method(grid, "BuildSide");
        var build = buildSide.Body.GetILProcessor();
        Insert(build, buildSide.Body.Instructions[0], build.Create(OpCodes.Ldsfld, dock),
            build.Create(OpCodes.Ldarg_0), build.Create(OpCodes.Ldfld, panel),
            build.Create(OpCodes.Ldarg_0), build.Create(OpCodes.Ldfld, canvas),
            build.Create(OpCodes.Ldarg_0), build.Create(OpCodes.Ldfld, container),
            build.Create(OpCodes.Callvirt, Invoke(dock)));

        // Only the compact grid keeps its custom panel inside the stock container.
        var owns = Method(grid, "OwnsStockGrid");
        var ownsIl = owns.Body.GetILProcessor();
        var childCount = owns.Body.Instructions.First(i => IsCall(i, "get_childCount")).Next;
        if (childCount.OpCode != OpCodes.Ldc_I4_1) throw new InvalidOperationException("Unexpected hangar stock child check.");
        childCount.OpCode = OpCodes.Ldarg_0;
        Insert(ownsIl, childCount.Next, ownsIl.Create(OpCodes.Ldfld, Field(grid, "_side")),
            ownsIl.Create(OpCodes.Ldc_I4_0), ownsIl.Create(OpCodes.Ceq));
        ExpandBranches(owns);

        var tick = Method(grid, "TickSide");
        var denominator = tick.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldfld && Equals(i.Operand, container));
        denominator.Operand = panel;
        var setPosition = tick.Body.Instructions.Single(i => IsCall(i, "set_position"));
        var slideWrite = tick.Body.Instructions.Single(i => i.OpCode == OpCodes.Stfld && Equals(i.Operand, Field(grid, "_slide")));
        var slideStart = tick.Body.Instructions.TakeWhile(i => i != slideWrite).Last(i => IsCall(i, "LayoutSide")).Next;
        var worldWidth = tick.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldc_R4 && Equals(i.Operand, 380f));
        Nop(slideStart, worldWidth);
        var positionStart = tick.Body.Instructions.TakeWhile(i => i != setPosition).Last(i =>
            i.OpCode == OpCodes.Ldfld && Equals(i.Operand, panel)).Previous;
        Nop(positionStart, setPosition.Next);
    }

    static void StabilizePylonPlacement(TypeDefinition layout, TypeDefinition markers)
    {
        var sideMethod = Method(layout, "Side");
        var sideType = sideMethod.ReturnType;
        var resolveSide = AddCallback(layout, "ResolveSide", true,
            sideMethod.Parameters.Select(p => p.ParameterType).Append(sideType).ToArray());
        Replace(sideMethod, il => new[] { il.Create(OpCodes.Ldsfld, resolveSide), il.Create(OpCodes.Ldarg_0),
            il.Create(OpCodes.Ldarg_1), il.Create(OpCodes.Ldarg_2), il.Create(OpCodes.Ldarg_3),
            il.Create(OpCodes.Callvirt, Invoke(resolveSide)), il.Create(OpCodes.Ret) });

        var slot = markers.NestedTypes.Single(t => t.Name == "Slot");
        slot.IsNestedAssembly = true;
        var box = Field(slot, "NearBox").FieldType;
        AddField(slot, "ColumnSide", sideType);
        AddField(slot, "NearLastSide", sideType);
        AddField(slot, "NearReference", box);
        var types = markers.Module.TypeSystem;
        var useLeft = AddCallback(markers, "UseLeftColumn", true, types.Single, types.Single, types.Single, slot, types.Boolean);
        var draw = Method(markers, "Draw");
        var il = draw.Body.GetILProcessor();
        var isLeft = draw.Body.Instructions.Single(i => IsCall(i, "IsLeft"));
        var loadX = draw.Body.Instructions.TakeWhile(i => i != isLeft).Last(i =>
            i.Operand is FieldReference field && field.Name == "Anchor").Previous;
        var slotLocal = (VariableDefinition)loadX.Operand;
        if (slotLocal.VariableType.FullName != slot.FullName) throw new InvalidOperationException("Unexpected pylon column slot.");
        Insert(il, loadX, il.Create(OpCodes.Ldsfld, useLeft));
        Insert(il, isLeft, il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldfld, Field(markers, "_scale")),
            il.Create(OpCodes.Ldloc, slotLocal));
        isLeft.OpCode = OpCodes.Callvirt;
        isLeft.Operand = Invoke(useLeft);
        ExpandBranches(draw);

        var tryNear = Method(layout, "TryNear");
        tryNear.IsAssembly = true;
        Method(layout, "Fits").IsAssembly = true;
        var list = tryNear.Parameters[2].ParameterType;
        var stablePlacement = AddCallback(markers, "PlaceNearStable", true, box, box, box,
            list, list, types.Single, slot, types.Boolean);
        var near = Method(markers, "PlaceNear");
        var body = near.Body.GetILProcessor();
        var calls = near.Body.Instructions.Where(i => IsCall(i, "TryNear")).ToArray();
        if (calls.Length != 2) throw new InvalidOperationException("Unexpected near-pylon candidates.");
        var first = calls[0];
        var desired = (VariableDefinition)first.Previous.Previous.Previous.Previous.Previous.Previous.Previous.Previous.Operand;
        var onSide = (VariableDefinition)first.Previous.Previous.Previous.Previous.Previous.Previous.Previous.Operand;
        var gap = near.Body.Variables[2];
        var target = (VariableDefinition)first.Previous.Operand;
        var initTarget = near.Body.Instructions.TakeWhile(i => i != first).Last(i => i.OpCode == OpCodes.Initobj).Previous;
        var storeFound = (Instruction)calls[1].Next.Operand;
        var nearSlot = (VariableDefinition)storeFound.Next.Operand;
        if (desired.VariableType.FullName != box.FullName || onSide.VariableType.FullName != box.FullName ||
            nearSlot.VariableType.FullName != slot.FullName || storeFound.OpCode != OpCodes.Stloc_S)
            throw new InvalidOperationException("Unexpected near-pylon placement locals.");
        Nop(initTarget, storeFound);
        Insert(body, storeFound, body.Create(OpCodes.Ldsfld, stablePlacement), body.Create(OpCodes.Ldloc, desired),
            body.Create(OpCodes.Ldloc, onSide), body.Create(OpCodes.Ldarg_1),
            body.Create(OpCodes.Ldarg_0), body.Create(OpCodes.Ldfld, Field(markers, "_nearObstacles")),
            body.Create(OpCodes.Ldarg_0), body.Create(OpCodes.Ldfld, Field(markers, "_nearPlaced")),
            body.Create(OpCodes.Ldloc, gap), body.Create(OpCodes.Ldloc, nearSlot), body.Create(OpCodes.Callvirt, Invoke(stablePlacement)),
            body.Create(OpCodes.Ldloc, nearSlot), body.Create(OpCodes.Ldfld, Field(slot, "NearBox")), body.Create(OpCodes.Stloc, target));
    }

    static FieldDefinition Field(TypeDefinition type, string name) => type.Fields.Single(f => f.Name == name);

    static FieldDefinition AddField(TypeDefinition type, string name, TypeReference fieldType, bool isStatic = false)
    {
        var field = new FieldDefinition(name, FieldAttributes.Assembly | (isStatic ? FieldAttributes.Static : 0), fieldType);
        type.Fields.Add(field);
        return field;
    }

    static FieldDefinition AddCallback(TypeDefinition owner, string name, bool hasResult, params TypeReference[] types)
    {
        var module = owner.Module;
        string kind = hasResult ? "Func" : "Action";
        var definition = new TypeReference("System", kind + "`" + types.Length, module, module.TypeSystem.CoreLibrary);
        var signature = new GenericInstanceType(definition);
        foreach (var type in types)
        {
            definition.GenericParameters.Add(new GenericParameter(definition));
            signature.GenericArguments.Add(type);
        }
        return AddField(owner, name, signature, true);
    }

    static MethodReference Invoke(FieldDefinition callback)
    {
        var delegateType = (GenericInstanceType)callback.FieldType;
        var parameters = delegateType.ElementType.GenericParameters;
        bool hasResult = delegateType.Name.StartsWith("Func", StringComparison.Ordinal);
        var module = callback.DeclaringType.Module;
        var invoke = new MethodReference("Invoke", hasResult ? parameters.Last() : module.TypeSystem.Void, delegateType) { HasThis = true };
        foreach (var parameter in parameters.Take(parameters.Count - (hasResult ? 1 : 0)))
            invoke.Parameters.Add(new ParameterDefinition(parameter));
        return invoke;
    }

    static bool IsCall(Instruction instruction, string name) =>
        instruction.Operand is MethodReference method && method.Name == name;

    static void Insert(ILProcessor il, Instruction before, params Instruction[] instructions)
    {
        foreach (var instruction in instructions) il.InsertBefore(before, instruction);
    }

    static void ExpandBranches(MethodDefinition method)
    {
        foreach (var instruction in method.Body.Instructions)
        {
            if (instruction.OpCode.OperandType != OperandType.ShortInlineBrTarget) continue;
            string name = instruction.OpCode.Code.ToString();
            instruction.OpCode = (OpCode)typeof(OpCodes).GetField(name.Substring(0, name.Length - 2)).GetValue(null);
        }
    }

    static MethodDefinition Method(TypeDefinition type, string name) => type.Methods.Single(m => m.Name == name);

    static void Replace(MethodDefinition method, Func<ILProcessor, Instruction[]> instructions)
    {
        method.Body.Instructions.Clear();
        method.Body.ExceptionHandlers.Clear();
        method.Body.Variables.Clear();
        var il = method.Body.GetILProcessor();
        foreach (var instruction in instructions(il)) il.Append(instruction);
    }

    static void Nop(Instruction from, Instruction to)
    {
        for (var instruction = from; instruction != to; instruction = instruction.Next)
        {
            instruction.OpCode = OpCodes.Nop;
            instruction.Operand = null;
        }
    }
}
