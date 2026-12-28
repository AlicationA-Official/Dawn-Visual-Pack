using System;
using System.Collections.Generic;
using System.ComponentModel;
using BepInEx.Configuration;
using UnityEngine;

namespace DawnVisualPack
{
    internal enum MenuLanguage { English, Français, Русский, 简体中文 }

    internal sealed partial class MenuText
    {
        static readonly string[] names = Enum.GetNames(typeof(MenuLanguage));
        static readonly Dictionary<string,string[]> words = Read(TextRows);
        static readonly Dictionary<string,string[]> choices = Read(ChoiceRows);
        static readonly string[][] phrases = Array.ConvertAll(ReportRows.Split(
            new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries), line => line.Split('|'));
        internal static string Report(string source)
        {
            if (Chinese || string.IsNullOrEmpty(source)) return source;
            foreach (var row in phrases) source = source.Replace(row[0],row[index+1]);
            return source;
        }
        static readonly Dictionary<object,string> values = new Dictionary<object,string>();
        static int index;
        readonly ConfigEntry<MenuLanguage> selected;
        readonly Dictionary<ConfigEntryBase,object[]> originals = new Dictionary<ConfigEntryBase,object[]>();
        internal bool Pending;
        internal static bool Chinese => index == 3;
        internal static string T(string key) => Chinese || !words.TryGetValue(key,out var row) ? key : row[index+1];

        static Dictionary<string,string[]> Read(string rows)
        {
            var result = new Dictionary<string,string[]>();
            foreach (var line in rows.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
            {
                var cells = line.Split('|');
                result.Add(cells[0],cells);
            }
            return result;
        }

        internal MenuText(ConfigFile file)
        {
            selected = file.Bind("General","Language",MenuLanguage.English,
                PluginConfig.Desc("语言","立即切换拂晓 F1 菜单语言。",PluginConfig.CatGeneral,200,false,drawer: Draw));
            foreach (var e in ((IDictionary<ConfigDefinition,ConfigEntryBase>)file).Values)
                if (words.ContainsKey(Key(e))) originals[e] = (object[])e.Description.Tags.Clone();
            Apply();
            selected.SettingChanged += (_,__) => Pending = true;
        }

        static string Key(ConfigEntryBase entry) => entry.Definition.Section + "/" + entry.Definition.Key;
        void Draw(ConfigEntryBase entry)
        {
            int i = GUILayout.SelectionGrid((int)selected.Value,names,2);
            if (i >= 0 && i < names.Length && i != (int)selected.Value) selected.Value = (MenuLanguage)i;
        }

        internal static string Option(object value) =>
            value is Enum && values.TryGetValue(value,out var label) ? label : null;

        // Only UI attributes change. File keys and serialized enum names stay intact.
        internal void Apply()
        {
            Pending = false;
            index = (int)selected.Value;
            if (index < 0 || index >= names.Length) index = 0;
            values.Clear();
            foreach (var item in originals)
            {
                var entry = item.Key;
                var tags = entry.Description.Tags;
                var key = Key(entry);
                var row = words[key];
                if (Chinese) { item.Value.CopyTo(tags,0); continue; }
                string help = row.Length == 7 ? row[4+index] : Help(key,row[1+index]);
                if (key.StartsWith("Neural/") && key != "Neural/CloudMotion" && key != "Neural/Status")
                    help += T(" 重启游戏后生效。");
                for (int i = 0; i < tags.Length; i++)
                {
                    var original = item.Value[i];
                    if (original is DisplayNameAttribute) tags[i] = new DisplayNameAttribute(row[1+index]);
                    if (original is DescriptionAttribute) tags[i] = new DescriptionAttribute(help);
                    if (original is CategoryAttribute category) tags[i] = new CategoryAttribute(T(category.Category));
                }
                if (choices.TryGetValue(key,out var options))
                {
                    var labels = options[index+1].Split(',');
                    var keys = Enum.GetValues(entry.SettingType);
                    if (keys.Length == labels.Length)
                        for (int i=0;i<labels.Length;i++) values[keys.GetValue(i)] = labels[i];
                }
            }
        }

        static string Help(string key,string title)
        {
            if (key.StartsWith("Weather/Cloud")) return title + ". " + T("仅限低配体积云。");
            if (key.StartsWith("Weather/Ocean")) return title + ". " + T("需要开启海浪与海面光影。");
            if (key.StartsWith("Weather/Shaft")) return title + ". " + T("需要开启太阳光束。");
            if (key.StartsWith("Immersion/") && key!="Immersion/Enabled") return title + ". " + T("需要开启纯美化总开关。");
            if (key.StartsWith("Hangar/") && key!="Hangar/Enabled") return title + ". " + T("需要开启机库美化。");
            return title + ".";
        }
    }
}
