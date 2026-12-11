// STAR FRONTIER — TD-025 / Balance generator v1.4 / Block00 v1.00 / Block01 v1.77
// Editor only. No external Excel package, no runtime dependency.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

public static class BalanceBlockAssetGenerator
{
    const string Menu = "STAR FRONTIER/Balance/";
    const string Baseline = "c3eddf8b28218a5da32412ab5ab2b42eab2161cd";
    const string DryKey = "SF.Balance.Block01.DryRun.v177";
    const string Root = "Assets/_Project/Content/Configs/";
    static readonly string[] Types = {"HullConfig", "ShipEquipmentConfig", "WeaponConfig", "EquipmentGroupConfig", "WeaponGroupConfig"};
    static readonly int[] Counts = {82, 280, 200, 41, 400};
    static readonly string[] Slots = {"Engine", "FuelTank", "Radar", "Scanner", "RepairDroid", "Grabber", "ShieldGenerator"};
    static readonly string[] HullFields = {"MaximumHullMin", "MaximumHullMax", "TurnRadius", "WeaponSlotCount", "AvailableComponentSlots", "CargoCapacityMin", "CargoCapacityMax"};
    static readonly string[] EquipFields = {"Slot", "MaximumDurability", "CargoSizeMin", "CargoSizeMax", "cargoSize", "SpeedMin", "SpeedMax", "EngineRangeMin", "EngineRangeMax", "FuelCapacityMin", "FuelCapacityMax", "RadarRangeMin", "RadarRangeMax", "ScannerRangeMin", "ScannerRangeMax", "RepairPerCycleMin", "RepairPerCycleMax", "GrabberStrengthMin", "GrabberStrengthMax", "GrabberRangeMin", "GrabberRangeMax", "ShieldMin", "ShieldMax"};
    static readonly string[] WeaponFields = {"baseDamageMin", "baseDamageMax", "rangeMin", "rangeMax", "cargoSizeMin", "cargoSizeMax", "maximumDurability", "usesAmmo", "maxAmmoChargesMin", "maxAmmoChargesMax"};
    static string Project => Directory.GetParent(Application.dataPath).FullName;
    static string Full(string path) => Path.Combine(Project, path);
    sealed class Report
    {
        public readonly List<string> Lines = new List<string>();
        public int Errors, Updated, Same, Missing, Migration;
        public void Add(string s) => Lines.Add(s);
        public void Error(string s) { Errors++; Add("ERROR " + s); }
        public void Save(string mode)
        {
            var dir = Full("Library/StarFrontierBalanceReports"); Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" + mode + ".txt");
            string summary = mode=="Block01_Validate"
                ? $"{mode}: {(Errors==0 && Updated==0 && Same==1003 ? "PASS" : "FAIL")}, errors={Errors}, mismatched_assets={Updated}, matched_assets={Same}, missing={Missing}, migration={Migration}"
                : $"{mode}: errors={Errors}, create=0, planned_update={Updated}, unchanged={Same}, missing={Missing}, migration={Migration}";
            File.WriteAllLines(path, new[]{summary}.Concat(Lines), new UTF8Encoding(false));
            if (Errors > 0) Debug.LogError(summary + "\n" + path); else Debug.Log(summary + "\n" + path);
            EditorUtility.DisplayDialog("STAR FRONTIER Balance", summary + "\n\n" + path, "OK");
        }
    }
    sealed class Row
    {
        public string Context;
        public Dictionary<string,string> Cells;
        public string Get(string name) { if (!Cells.TryGetValue(name, out var s)) throw new Exception(Context + ": missing column " + name); return s; }
        public string Need(string name) { string s = Get(name); if (string.IsNullOrWhiteSpace(s)) throw new Exception(Context + ": empty " + name); return s; }
        public int Int(string name) { if (!int.TryParse(Need(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)) throw new Exception(Context + ": invalid integer " + name); return x; }
    }
    // OOXML reader: uses workbook relationships, shared/inline strings; no formula evaluation.
    sealed class Book : IDisposable
    {
        readonly ZipArchive zip;
        readonly Dictionary<string,string> sheets = new Dictionary<string,string>(StringComparer.Ordinal);
        readonly List<string> shared = new List<string>();
        static readonly XNamespace X = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        static readonly XNamespace P = "http://schemas.openxmlformats.org/package/2006/relationships";
        XDocument Doc(string path) { var e = zip.GetEntry(path) ?? throw new Exception("Missing OOXML part " + path); using(var s=e.Open()) return XDocument.Load(s); }
        public Book(string path)
        {
            zip = ZipFile.OpenRead(path);
            try {
                var rel = Doc("xl/_rels/workbook.xml.rels").Root.Elements(P+"Relationship").ToDictionary(e=>(string)e.Attribute("Id"), e=>(string)e.Attribute("Target"));
                foreach(var e in Doc("xl/workbook.xml").Descendants(X+"sheet")) {
                    string t=rel[(string)e.Attribute(R+"id")];
                    if (t.Contains("..") || t.Contains(":")) throw new Exception("Unsupported workbook relationship " + t);
                    sheets.Add((string)e.Attribute("name"), t.StartsWith("/")?t.TrimStart('/'):"xl/"+t);
                }
                if(zip.GetEntry("xl/sharedStrings.xml")!=null) foreach(var si in Doc("xl/sharedStrings.xml").Descendants(X+"si")) shared.Add(string.Concat(si.Descendants(X+"t").Select(t=>t.Value)));
            } catch { zip.Dispose(); throw; }
        }
        public List<Row> Read(string name)
        {
            var data=Doc(sheets[name]).Descendants(X+"sheetData").Single();
            var raw=new List<Dictionary<string,string>>(); var numbers=new List<string>();
            foreach(var r in data.Elements(X+"row")) {
                var d=new Dictionary<string,string>();
                foreach(var c in r.Elements(X+"c")) {
                    string col=new string(((string)c.Attribute("r")).TakeWhile(char.IsLetter).ToArray());
                    string type=(string)c.Attribute("t"), v=(string)c.Element(X+"v")??"";
                    if(c.Element(X+"f")!=null) {
                        // Block00 v1.00: the totals footer on "01 Типы" is not
                        // input data. The real counts are checked against the
                        // 38 type rows, 864 assets and 542 field rows below.
                        // Only the three summary columns may contain formulas.
                        if(name=="01 Типы" && (col=="D"||col=="E"||col=="F")) {
                            var label=r.Elements(X+"c").SingleOrDefault(cell=>
                                new string(((string)cell.Attribute("r")).TakeWhile(char.IsLetter).ToArray())=="C");
                            if(label!=null && label.Element(X+"f")==null) {
                                string labelType=(string)label.Attribute("t");
                                string labelValue=(string)label.Element(X+"v")??"";
                                if(labelType=="s") labelValue=shared[int.Parse(labelValue,CultureInfo.InvariantCulture)];
                                else if(labelType=="inlineStr") labelValue=string.Concat(label.Descendants(X+"t").Select(t=>t.Value));
                                if(labelValue=="ИТОГО") { d.Add(col,""); continue; }
                            }
                        }
                        throw new Exception(name+"!"+(string)c.Attribute("r")+": formula not permitted in import table");
                    }
                    if(type=="e") throw new Exception(name+": Excel error "+v);
                    if(type=="s") v=shared[int.Parse(v,CultureInfo.InvariantCulture)];
                    else if(type=="inlineStr") v=string.Concat(c.Descendants(X+"t").Select(t=>t.Value));
                    d.Add(col,v);
                }
                if(d.Values.All(string.IsNullOrWhiteSpace)) continue;
                raw.Add(d); numbers.Add((string)r.Attribute("r"));
            }
            if(raw.Count==0) throw new Exception("Empty sheet "+name);
            var headers=raw[0].Where(x=>!string.IsNullOrWhiteSpace(x.Value)).ToDictionary(x=>x.Key,x=>x.Value);
            if(headers.Values.Distinct().Count()!=headers.Count) throw new Exception("Duplicate headers "+name);
            return raw.Skip(1).Select((d,i)=>new Row{Context=name+"!"+numbers[i+1],Cells=headers.ToDictionary(h=>h.Value,h=>d.TryGetValue(h.Key,out var value)?value:"")}).ToList();
        }
        public void Dispose()=>zip.Dispose();
    }
    sealed class GitResult { public int Code; public string Out, Err; }
    static GitResult Git(params string[] args)
    {
        // Arguments here are constants/SHA only (no workbook input).
        // Git -z returns raw UTF-8 paths, including Cyrillic names. Do not
        // decode them using the Unity Editor process locale.
        var start=new ProcessStartInfo("git", string.Join(" ",args)){
            WorkingDirectory=Project,UseShellExecute=false,
            RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true,
            StandardOutputEncoding=new UTF8Encoding(false,true),
            StandardErrorEncoding=new UTF8Encoding(false)
        };
        using(var p=Process.Start(start)) {
            var stdout=p.StandardOutput.ReadToEndAsync(); var stderr=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(30000)){p.Kill();throw new Exception("git timeout");}
            return new GitResult{Code=p.ExitCode,Out=stdout.GetAwaiter().GetResult(),Err=stderr.GetAwaiter().GetResult()};
        }
    }
    static string GitCheck(params string[] args) { var r=Git(args); if(r.Code!=0) throw new Exception("git "+string.Join(" ",args)+": "+r.Err); return r.Out; }
    static string Head(Report report)
    {
        string head=GitCheck("rev-parse","HEAD").Trim(); report.Add("HEAD="+head);
        GitCheck("merge-base","--is-ancestor",Baseline,"HEAD");
        report.Add("Baseline is ancestor of HEAD: "+Baseline); return head;
    }
    static void CheckPath(string path) { if(!path.StartsWith(Root,StringComparison.Ordinal)||!path.EndsWith(".asset",StringComparison.Ordinal)||path.Contains("..")||path.Contains("\\")||Path.IsPathRooted(path)) throw new Exception("Invalid assetPath "+path); }
    static string Hash(string path) { using(var sha=SHA256.Create()) using(var stream=File.OpenRead(path)) return Convert.ToBase64String(sha.ComputeHash(stream)); }
    static string Fingerprint(IEnumerable<string> lines) { using(var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",lines)))); }
    static void Capture(string path, Dictionary<string,string> snapshot)
    {
        foreach(string p in new[]{path,path+".meta"}) { if(!File.Exists(Full(p))) throw new Exception("Missing file "+p); snapshot.Add(p,Hash(Full(p))); }
    }
    static void CompareSnapshot(Dictionary<string,string> snapshot, Report report)
    {
        foreach(var p in snapshot) if(!File.Exists(Full(p.Key))||Hash(Full(p.Key))!=p.Value) report.Error("Protected file changed: "+p.Key);
    }
    static void ValidateRefs(Object asset, string path, Report report)
    {
        using(var so=new SerializedObject(asset)) {
            var p=so.GetIterator(); while(p.Next(true)) if(p.propertyType==SerializedPropertyType.ObjectReference&&p.objectReferenceValue==null&&p.objectReferenceInstanceIDValue!=0) report.Error(path+": missing reference "+p.propertyPath);
        }
        foreach(string dep in AssetDatabase.GetDependencies(path,false)) if(!dep.StartsWith("Packages/")&&!File.Exists(Full(dep))&&!Directory.Exists(Full(dep))) report.Error(path+": missing dependency "+dep);
        // Missing GUIDs may not appear in AssetDatabase.GetDependencies.
        string yaml=File.ReadAllText(Full(path));
        if(yaml.StartsWith("%YAML",StringComparison.Ordinal)) foreach(System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(yaml,@"\bguid:\s*([0-9a-fA-F]{32})\b")) {
            string guid=m.Groups[1].Value.ToLowerInvariant();
            if(guid=="00000000000000000000000000000000"||guid=="0000000000000000e000000000000000"||guid=="0000000000000000f000000000000000")continue;
            if(string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(guid)))report.Error(path+": unresolved serialized GUID "+guid);
        }
    }
    static void Block00(string file, Report report, Dictionary<string,string> snapshot)
    {
        using(var book=new Book(file)) {
            var types=book.Read("01 Типы").Where(r=>r.Get("Тип конфига")!="ИТОГО").ToDictionary(r=>r.Need("Тип конфига"),r=>r.Int("В GitHub, шт."));
            var rows=book.Read("02 Assets"); var fields=book.Read("03 Поля");
            if(types.Count!=38||rows.Count!=864||fields.Count!=542) throw new Exception("Block00 expected 38 types / 864 assets / 542 fields");
            foreach(var field in fields) if(!types.ContainsKey(field.Need("Тип конфига"))||field.Need("Решение по полю")!="Оставить") report.Error(field.Context+": not KEEP_EXISTING");
            var changed=new HashSet<string>(GitCheck("diff","--name-only","-z",Baseline,"--","Assets/_Project/Content/Configs").Split('\0'),StringComparer.Ordinal);
            var baselinePaths=new HashSet<string>(GitCheck("ls-tree","-r","--name-only","-z",Baseline,"--","Assets/_Project/Content/Configs").Split('\0'),StringComparer.Ordinal);
            var seen=new HashSet<string>(StringComparer.Ordinal); var guids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var row in rows) try {
                string path=row.Need("assetPath"), type=row.Need("Тип конфига"); CheckPath(path);
                if(!seen.Add(path)||!types.ContainsKey(type)||row.Need("operation")!="KEEP_EXISTING"||row.Need("sourceCommit")!=Baseline) throw new Exception("Invalid/duplicate protected row "+path);
                foreach(var protectedPath in new[]{path,path+".meta"}) {
                    if(!baselinePaths.Contains(protectedPath))
                        report.Error("Block00 path absent from baseline git tree: "+protectedPath);
                    if(changed.Contains(protectedPath))
                        report.Error("Block00 local git diff against baseline: "+protectedPath);
                }
                Capture(path,snapshot);
                var obj=AssetDatabase.LoadMainAssetAtPath(path); if(obj==null||obj.GetType().Name!=type) throw new Exception("Missing/wrong type "+path+" expected "+type);
                if(EditorUtility.IsDirty(obj)) report.Error("Unsaved protected asset: "+path);
                string guid=AssetDatabase.AssetPathToGUID(path); if(string.IsNullOrEmpty(guid)||!guids.Add(guid)||AssetDatabase.GUIDToAssetPath(guid)!=path) report.Error("Invalid/duplicate GUID: "+path);
                ValidateRefs(obj,path,report); report.Same++;
            } catch(Exception e){report.Error(row.Context+": "+e.Message);}
            foreach(var t in types) {
                var expected=new HashSet<string>(rows.Where(r=>r.Get("Тип конфига")==t.Key).Select(r=>r.Get("assetPath")),StringComparer.Ordinal);
                var actual=new HashSet<string>(AssetDatabase.FindAssets("t:"+t.Key).Select(AssetDatabase.GUIDToAssetPath).Where(p=>p.StartsWith("Assets/",StringComparison.Ordinal)&&AssetDatabase.LoadMainAssetAtPath(p)?.GetType().Name==t.Key),StringComparer.Ordinal);
                if(expected.Count!=t.Value) report.Error(t.Key+": table count "+expected.Count+" != "+t.Value);
                foreach(var p in actual.Except(expected)) report.Error("Unexpected Block00 asset "+t.Key+": "+p);
                foreach(var p in expected.Except(actual)) report.Error("Absent Block00 asset "+t.Key+": "+p);
            }
            report.Add("Block00: checked paths, exact types, .meta, GUID, baseline git diff, dependencies. No write operation.");
        }
    }
    sealed class Plan : IDisposable
    {
        public Row Row; public string Type, Id, Path; public BaseConfig Asset; public SerializedObject SO; public bool Changed;
        public void Dispose()=>SO?.Dispose();
    }
    static SerializedProperty Prop(SerializedObject so,string field) => so.FindProperty(field)??throw new Exception("Serialized property not found: "+field);
    static int ReadInt(SerializedProperty p) { if(p.propertyType==SerializedPropertyType.Boolean)return p.boolValue?1:0; if(p.propertyType==SerializedPropertyType.Integer||p.propertyType==SerializedPropertyType.Enum)return p.intValue; throw new Exception("Expected integer/enum: "+p.propertyPath); }
    static void SetInt(Plan p, SerializedProperty prop,int value,Report report)
    {
        if(prop.propertyType==SerializedPropertyType.Boolean&&value!=0&&value!=1) throw new Exception("Boolean must be 0/1: "+prop.propertyPath);
        int old=ReadInt(prop); if(old==value)return;
        p.Changed=true; report.Add($"UPDATE {p.Path} {prop.propertyPath}: {old} -> {value}");
        if(prop.propertyType==SerializedPropertyType.Boolean)prop.boolValue=value!=0; else prop.intValue=value;
    }
    static void SetNumber(Plan p,string field,Report report)
    {
        var prop=Prop(p.SO,field);
        if(prop.propertyType==SerializedPropertyType.Float) {
            if(!float.TryParse(p.Row.Need(field),NumberStyles.Float,CultureInfo.InvariantCulture,out float v)||float.IsNaN(v)||float.IsInfinity(v)||v<0) throw new Exception("Invalid float "+field);
            if(prop.floatValue!=v){p.Changed=true;report.Add($"UPDATE {p.Path} {field}: {prop.floatValue} -> {v}");prop.floatValue=v;}
        } else { int v=p.Row.Int(field); if(v<0) throw new Exception("Negative "+field); SetInt(p,prop,v,report); }
    }
    static void CheckLevel(Plan p,string field,int value) { if(value<0||value>10||ReadInt(Prop(p.SO,field))!=value)throw new Exception("Level mismatch "+p.Id); }
    static void Range(Row r,string a,string b,int min) { int x=r.Int(a),y=r.Int(b); if(x<min||y<x)throw new Exception(r.Context+": invalid range "+a+"/"+b); }
    static void SetRef(Plan p,SerializedProperty prop,Object obj,Report report) { if(prop.propertyType!=SerializedPropertyType.ObjectReference)throw new Exception("Expected object ref "+prop.propertyPath); if(prop.objectReferenceValue==obj)return; p.Changed=true;report.Add("UPDATE "+p.Path+" "+prop.propertyPath+": "+(prop.objectReferenceValue==null?"null":AssetDatabase.GetAssetPath(prop.objectReferenceValue))+" -> "+AssetDatabase.GetAssetPath(obj));prop.objectReferenceValue=obj; }
    static void Size(Plan p,SerializedProperty prop,int size,Report report) { if(!prop.isArray)throw new Exception("Not array: "+prop.propertyPath); if(prop.arraySize==size)return;p.Changed=true;report.Add($"UPDATE {p.Path} {prop.propertyPath}.size: {prop.arraySize} -> {size}");prop.arraySize=size; }
    static Plan Resolve(Dictionary<string,Plan> index,string id,string type) { if(!index.TryGetValue(id,out var p)||p.Type!=type)throw new Exception("Unresolved exact "+type+" ID: "+id);return p; }
    static string Owner(string id) { if(id.Contains("_ai_"))return "ai";if(id.Contains("_ancients_")||id.StartsWith("weapon_ancient_",StringComparison.Ordinal)||id.StartsWith("weapon_group_enemy_ancient_",StringComparison.Ordinal))return "ancients";if(id.Contains("_infected_"))return "infected";return "ally"; }
    static int Faction(string owner) { switch(owner){case "ally":return 0;case "ai":return 10;case "ancients":return 20;case "infected":return 30;default:throw new Exception("Unknown owner "+owner);} }
    static void Prepare(Plan p, Dictionary<string,Plan> index, Report report)
    {
        Row r=p.Row; int level;
        switch(p.Type) {
            case "HullConfig":
                level=r.Int("Level");CheckLevel(p,"Level",level);
                if(((HullConfig)p.Asset).EnemyOnly!=(Owner(p.Id)!="ally"))throw new Exception("Hull owner mismatch");
                if(level==0) { if(!r.Need("action").StartsWith("PRESERVE_L0_ALL_FIELDS"))throw new Exception("Invalid L0 action"); report.Add("KEEP L0 "+p.Path);break; }
                Range(r,"MaximumHullMin","MaximumHullMax",1);Range(r,"CargoCapacityMin","CargoCapacityMax",0);
                if(r.Int("AvailableComponentSlots")>127||r.Int("WeaponSlotCount")>5)throw new Exception("Invalid slot mask/count");
                foreach(var f in HullFields) SetNumber(p,f,report); break;
            case "ShipEquipmentConfig":
                level=r.Int("Level");CheckLevel(p,"Level",level);if(level<1)throw new Exception("Equipment L0 not allowed");
                int slot=r.Int("Slot");if(slot<0||slot>=Slots.Length||Slots[slot]!=r.Need("slotName"))throw new Exception("Invalid equipment slot");
                if(ReadInt(Prop(p.SO,"Slot"))!=slot)throw new Exception("Existing equipment slot mismatch");
                if(((ShipEquipmentConfig)p.Asset).EnemyOnly!=(r.Need("owner")!="ally"))throw new Exception("Equipment owner mismatch");
                Faction(r.Need("owner"));
                if(r.Int("cargoSize")!=r.Int("CargoSizeMin"))throw new Exception("cargoSize mismatch");
                for(int i=0;i<EquipFields.Length;i++) { string f=EquipFields[i]; if(f.EndsWith("Min"))Range(r,f,f.Substring(0,f.Length-3)+"Max",f=="CargoSizeMin"?1:0); }
                foreach(var f in EquipFields) {
                    if(f=="MaximumDurability"&&r.Get(f)==""&&slot==6){report.Add("KEEP legacy shield durability "+p.Id);continue;}
                    if(f=="MaximumDurability"&&r.Int(f)<1)throw new Exception("Invalid durability");SetNumber(p,f,report);
                }break;
            case "WeaponConfig":
                level=r.Int("level");CheckLevel(p,"level",level);if(level<1)throw new Exception("Weapon L0 not allowed");
                if(((WeaponConfig)p.Asset).EnemyOnly!=(r.Need("owner")!="ally")||Faction(r.Need("owner"))!=Faction(Owner(p.Id)))throw new Exception("Weapon owner mismatch");
                Range(r,"baseDamageMin","baseDamageMax",1);Range(r,"rangeMin","rangeMax",0);Range(r,"cargoSizeMin","cargoSizeMax",1);Range(r,"maxAmmoChargesMin","maxAmmoChargesMax",0);
                int ammo=r.Int("usesAmmo");if(ammo<0||ammo>1||r.Int("maximumDurability")<1|| (ammo==0&&r.Int("maxAmmoChargesMax")!=0)||(ammo==1&&r.Int("maxAmmoChargesMin")<1))throw new Exception("Invalid ammo/durability");
                if(((WeaponConfig)p.Asset).IsMissile()&&ammo!=1)throw new Exception("OnValidate would force missile ammo");
                foreach(var f in WeaponFields)SetNumber(p,f,report);break;
            case "EquipmentGroupConfig":
                level=r.Int("Level");if(level<0||level>10||Faction(r.Need("owner"))!=Faction(Owner(p.Id)))throw new Exception("Equipment group level/owner mismatch");SetInt(p,Prop(p.SO,"Level"),level,report);
                var list=Prop(p.SO,"slotGroups"); var occupied=Enumerable.Range(0,Slots.Length).Where(i=>!string.IsNullOrEmpty(r.Get(Slots[i]))).ToList();
                if(level==0&&(occupied.Count!=1||occupied[0]!=0))throw new Exception("L0 must contain only L1 engine");
                Size(p,list,occupied.Count,report);
                for(int i=0;i<occupied.Count;i++) { int s=occupied[i];var eq=Resolve(index,r.Need(Slots[s]),"ShipEquipmentConfig");if(eq.Row.Int("Slot")!=s||eq.Row.Int("Level")!=Math.Max(1,level)||eq.Row.Need("owner")!=r.Need("owner"))throw new Exception("Equipment slot/level/owner mismatch "+eq.Id);
                    var entry=list.GetArrayElementAtIndex(i);SetInt(p,entry.FindPropertyRelative("Slot"),s,report);var refs=entry.FindPropertyRelative("Equipment");Size(p,refs,1,report);SetRef(p,refs.GetArrayElementAtIndex(0),eq.Asset,report);
                }break;
            case "WeaponGroupConfig":
                level=r.Int("level");if(level<1||level>10)throw new Exception("Invalid weapon group level");
                var hull=Resolve(index,r.Need("Audit_HullID"),"HullConfig");int count=r.Int("weaponCount"), faction=r.Int("enemyFaction");
                if(faction!=Faction(r.Need("owner"))||Faction(Owner(p.Id))!=faction||Faction(Owner(hull.Id))!=faction||hull.Row.Int("Level")!=level||count!=hull.Row.Int("WeaponSlotCount")||count<1||count>5)throw new Exception("Weapon group hull/level/faction/count mismatch");
                var ids=Enumerable.Range(1,5).Select(i=>r.Get("weaponConfig"+i.ToString("00"))).Where(s=>!string.IsNullOrWhiteSpace(s)).ToList();
                if(ids.Count!=count||ids.Distinct().Count()!=count)throw new Exception("Weapon count or repeated ID (TD-026)");
                SetInt(p,Prop(p.SO,"enemyFaction"),faction,report);SetInt(p,Prop(p.SO,"weaponCount"),count,report);var weapons=Prop(p.SO,"weaponConfigs");Size(p,weapons,count,report);
                for(int i=0;i<count;i++){var weapon=Resolve(index,ids[i],"WeaponConfig");if(weapon.Row.Int("level")!=level||Faction(weapon.Row.Need("owner"))!=faction)throw new Exception("Weapon level/faction mismatch "+weapon.Id);SetRef(p,weapons.GetArrayElementAtIndex(i),weapon.Asset,report);}break;
        }
    }
    // Block01 v1.77 exports 50 Ancients group IDs in plural form, while
    // the existing Unity assets use the singular "ancient". Resolve only
    // this exact known discrepancy, without renaming assets or serialized IDs.
    // The existing object type, ID, GUID and faction remain subject to checks.
    static void ResolveAncientsGroupPath(Row row,string type,ref string id,ref string path,Report report)
    {
        const string prefix="weapon_group_enemy_ancients_";
        const string folder=Root+"WeaponGroups/Enemy/Ancients/";
        if(type!="WeaponGroupConfig"||!id.StartsWith(prefix,StringComparison.Ordinal))return;
        if(!System.Text.RegularExpressions.Regex.IsMatch(id,@"^weapon_group_enemy_ancients_L(0[1-9]|10)_0[1-5]$")||
           path!=folder+id+".asset"||row.Need("owner")!="ancients"||row.Int("enemyFaction")!=20)
            throw new Exception("Invalid Block01 v1.77 Ancients group alias: "+id);
        string actualId="weapon_group_enemy_ancient_"+id.Substring(prefix.Length);
        string actualPath=folder+actualId+".asset";
        // Never prefer one asset silently if both names exist.
        if(File.Exists(Full(path))||File.Exists(Full(path+".meta"))||
           AssetDatabase.LoadMainAssetAtPath(path)!=null)
            throw new Exception("Ambiguous Ancients group identity: "+path+" | "+actualPath);
        var existing=AssetDatabase.LoadMainAssetAtPath(actualPath) as WeaponGroupConfig;
        if(existing==null||existing.Id!=actualId)
            throw new Exception("Missing/mismatched existing Ancients group: "+actualPath);
        using(var so=new SerializedObject(existing))
            if(ReadInt(Prop(so,"enemyFaction"))!=20)
                throw new Exception("Existing Ancients group faction mismatch: "+actualPath);
        report.Add("SOURCE_ALIAS "+id+" -> "+actualId+" | "+path+" -> "+actualPath+" (preserve existing ID/GUID)");
        id=actualId;path=actualPath;
    }
    static List<Plan> Build(Book book, Dictionary<string,string> protectedFiles, Report report)
    {
        var plans=new List<Plan>();var index=new Dictionary<string,Plan>(StringComparer.Ordinal);var paths=new HashSet<string>(StringComparer.Ordinal);var guids=new HashSet<string>(StringComparer.Ordinal);
        try {
            for(int i=0;i<Types.Length;i++) {
                string type=Types[i];var rows=book.Read(type);if(rows.Count!=Counts[i])report.Error(type+": expected "+Counts[i]+", got "+rows.Count);
                foreach(var row in rows) try {
                    string id=row.Need("id"),path=row.Need("assetPath");CheckPath(path);
                    ResolveAncientsGroupPath(row,type,ref id,ref path,report);CheckPath(path);
                    if(!paths.Add(path)||index.ContainsKey(id)||protectedFiles.ContainsKey(path))throw new Exception("Duplicate or Block00 target "+path);
                    var a=AssetDatabase.LoadMainAssetAtPath(path) as BaseConfig;
                    if(a==null){report.Missing++;throw new Exception("Target missing; creation prohibited by preservation contract: "+path);}
                    if(a.GetType().Name!=type||a.Id!=id)throw new Exception("Target type/serialized id mismatch: "+path);
                    if(EditorUtility.IsDirty(a))throw new Exception("Target has unsaved edits: "+path);
                    if(!File.Exists(Full(path))||!File.Exists(Full(path+".meta")))throw new Exception("Missing asset or meta: "+path);
                    string guid=AssetDatabase.AssetPathToGUID(path);if(string.IsNullOrEmpty(guid)||!guids.Add(guid)||AssetDatabase.GUIDToAssetPath(guid)!=path)throw new Exception("Invalid/duplicate target GUID: "+path);
                    ValidateRefs(a,path,report);
                    var p=new Plan{Row=row,Type=type,Id=id,Path=path,Asset=a,SO=new SerializedObject(a)};plans.Add(p);index.Add(id,p);
                }catch(Exception e){report.Error(row.Context+": "+e.Message);}
                var seen=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach(string guid in AssetDatabase.FindAssets("t:"+type)) {
                    string path=AssetDatabase.GUIDToAssetPath(guid);var a=AssetDatabase.LoadMainAssetAtPath(path) as BaseConfig;
                    if(a==null||a.GetType().Name!=type)continue;
                    if(string.IsNullOrWhiteSpace(a.Id)){report.Error("Empty serialized ID: "+path);continue;}
                    if(seen.TryGetValue(a.Id,out string other)&&other!=path)report.Error("Duplicate live ID "+a.Id+": "+other+" | "+path);else seen[a.Id]=path;
                }
            }
            foreach(var p in plans)try{Prepare(p,index,report);if(p.Changed)report.Updated++;else report.Same++;}catch(Exception e){report.Error(p.Row.Context+" / "+p.Id+": "+e.Message);}
            foreach(var p in plans.Where(x=>x.Type=="HullConfig"))try {
                var g=Resolve(index,p.Row.Need("Audit_EquipmentGroupID"),"EquipmentGroupConfig");int mask=p.Row.Int("Level")==0?ReadInt(Prop(p.SO,"AvailableComponentSlots")):p.Row.Int("AvailableComponentSlots");int available=Enumerable.Range(0,7).Where(i=>g.Row.Get(Slots[i])!="").Aggregate(0,(a,i)=>a|(1<<i));
                if(g.Row.Int("Level")!=p.Row.Int("Level")||g.Row.Need("owner")!=Owner(p.Id)||(mask&~available)!=0)throw new Exception("Allowed hull slots not covered by equipment group");
                if((available&~mask)!=0)report.Add("INFO shared equipment group filtered by hull mask in PickComponents: "+p.Id);
                int n=p.Row.Int("Level")==0?ReadInt(Prop(p.SO,"WeaponSlotCount")):p.Row.Int("WeaponSlotCount");
                if(n!=p.Row.Int("WeaponSlotCount"))throw new Exception("Preserved L0 weapon count differs from model");
            }catch(Exception e){report.Error(p.Row.Context+": "+e.Message);}
            return plans;
        }catch{foreach(var p in plans)p.Dispose();throw;}
    }
    static void MigrationAudit(Book book, List<Plan> plans, Dictionary<string,string> protectedFiles, Report report)
    {
        var rows=book.Read("Migration");if(rows.Count!=240)report.Error("Migration: expected 240 rows, got "+rows.Count);
        var targets=plans.ToDictionary(p=>p.Id,StringComparer.Ordinal);var ids=new HashSet<string>(StringComparer.Ordinal);var oldPaths=new HashSet<string>(StringComparer.Ordinal);var tokens=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var row in rows)try {
            string type=row.Need("configType"),old=row.Need("oldID"),target=row.Need("targetID"),path=row.Need("oldPath"),newPath=row.Need("targetPath");CheckPath(path);CheckPath(newPath);
            if(!ids.Add(old)||!oldPaths.Add(path)||old==target||targets.ContainsKey(old)||protectedFiles.ContainsKey(path)||row.Need("action")!="REMAP_BEFORE_DELETE")throw new Exception("Invalid migration row "+old);
            var p=Resolve(targets,target,type);if(p.Path!=newPath)throw new Exception("Migration target path mismatch "+target);
            var a=AssetDatabase.LoadMainAssetAtPath(path) as BaseConfig;
            if(a!=null){if(a.Id!=old||a.GetType().Name!=type||!File.Exists(Full(path+".meta")))throw new Exception("Legacy ID/type/meta mismatch: "+path);string guid=AssetDatabase.AssetPathToGUID(path);if(string.IsNullOrEmpty(guid))throw new Exception("Missing legacy GUID: "+path);tokens.Add(guid,old);}
            else {report.Add("REVIEW legacy asset absent: "+path);if(File.Exists(Full(path))||File.Exists(Full(path+".meta")))report.Error("Legacy path exists but asset cannot load: "+path);}
            tokens.Add(old,old);report.Migration++;report.Add("MIGRATION "+old+" -> "+target+" (no writes)");
        }catch(Exception e){report.Error(row.Context+": "+e.Message);}
        var ext=new HashSet<string>(new[]{".asset",".prefab",".unity",".json",".csv",".txt",".cs",".xml",".yaml",".yml",".controller",".overrideController",".mat"},StringComparer.OrdinalIgnoreCase);
        // Scan text assets, including string IDs; reports candidates, not proof of completed migration.
        var rx=new System.Text.RegularExpressions.Regex(@"[A-Za-z0-9_]+",System.Text.RegularExpressions.RegexOptions.Compiled);
        int hits=0, protectedHits=0;
        foreach(string absolute in Directory.EnumerateFiles(Application.dataPath,"*",SearchOption.AllDirectories)) {
            if(!ext.Contains(Path.GetExtension(absolute)))continue;
            string path="Assets"+absolute.Substring(Application.dataPath.Length).Replace('\\','/');if(oldPaths.Contains(path))continue;
            try {
                // Binary assets cannot be searched reliably as text. Unity dependency scan supplements them below.
                string content=File.ReadAllText(absolute);if(content.IndexOf('\0')>=0)continue;
                var matches=new HashSet<string>(StringComparer.Ordinal);
                foreach(System.Text.RegularExpressions.Match m in rx.Matches(content))if(tokens.TryGetValue(m.Value,out var id))matches.Add(id);
                foreach(string id in matches){bool protect=protectedFiles.ContainsKey(path);report.Add((protect?"PROTECTED_REFERENCE ":"REFERENCE_CANDIDATE ")+id+" in "+path);hits++;if(protect)protectedHits++;}
            }catch(Exception e){report.Error("Reference scan failed "+path+": "+e.Message);}
        }
        foreach(string path in AssetDatabase.GetAllAssetPaths().Where(p=>p.StartsWith("Assets/",StringComparison.Ordinal)&&ext.Contains(Path.GetExtension(p))&&!oldPaths.Contains(p))) {
            foreach(string dep in AssetDatabase.GetDependencies(path,false))if(oldPaths.Contains(dep)) {
                report.Add((protectedFiles.ContainsKey(path)?"PROTECTED_DEPENDENCY ":"LEGACY_DEPENDENCY ")+path+" -> "+dep);
                hits++;if(protectedFiles.ContainsKey(path))protectedHits++;
            }
        }
        report.Add($"Migration candidates={hits}, protected candidates={protectedHits}. No remap or delete. Actual runtime/save migrations and external saves require separate QA.");
    }
    static string Choose(string title) => EditorUtility.OpenFilePanel(title,Project,"xlsx");
    [MenuItem(Menu+"Block 00/Validate existing assets",false,100)]
    public static void ValidateBlock00()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode){Debug.LogError("Balance tool is Edit Mode only");return;}
        string file=Choose("Select Block00 v1.00 XLSX");if(file=="")return;var report=new Report();
        try{Head(report);Block00(file,report,new Dictionary<string,string>(StringComparer.Ordinal));}catch(Exception e){report.Error(e.ToString());}
        report.Save("Block00_Validate");
    }
    [MenuItem(Menu+"Block 01/Dry Run",false,110)] public static void DryRun()=>Run01(false,false);
    [MenuItem(Menu+"Block 01/Apply asset changes",false,111)] public static void Apply()=>Run01(true,false);
    [MenuItem(Menu+"Block 01/Validate",false,112)] public static void ValidateBlock01()=>Run01(false,false,true);
    [MenuItem(Menu+"Block 01/Migration audit",false,113)] public static void Audit()=>Run01(false,true);
    static string[] Allowed(Plan p)
    {
        switch(p.Type){case "HullConfig":return p.Row.Int("Level")==0?Array.Empty<string>():HullFields;case "ShipEquipmentConfig":return EquipFields.Where(f=>f!="MaximumDurability"||p.Row.Get(f)!="").ToArray();case "WeaponConfig":return WeaponFields;case "EquipmentGroupConfig":return new[]{"Level","slotGroups"};case "WeaponGroupConfig":return new[]{"enemyFaction","weaponCount","weaponConfigs"};default:throw new Exception(p.Type);}
    }
    // EditorJsonUtility includes serialized private fields and Unity object references.
    // Compare all top-level values outside the whitelist, allowing Unity to normalize YAML syntax.
    static Dictionary<string,string> ProtectedValues(Object asset,string[] allowed)
    {
        string json=EditorJsonUtility.ToJson(asset,false);var set=new HashSet<string>(allowed,StringComparer.Ordinal);
        var values=new Dictionary<string,string>(StringComparer.Ordinal);int i=0;
        Action ws=()=>{while(i<json.Length&&char.IsWhiteSpace(json[i]))i++;};
        Func<string> quoted=()=>{
            if(i>=json.Length||json[i]!='"')throw new Exception("Expected JSON string");int start=i++;
            while(i<json.Length){char c=json[i++];if(c=='\\'){if(i>=json.Length)throw new Exception("Invalid JSON escape");i++;continue;}if(c=='"')return json.Substring(start,i-start);}
            throw new Exception("Unterminated JSON string");
        };
        ws();if(i>=json.Length||json[i++]!='{')throw new Exception("Expected serialized JSON object");
        while(true){
            ws();if(i>=json.Length)throw new Exception("Invalid serialized JSON");if(json[i]=='}')break;
            string key=quoted();key=key.Substring(1,key.Length-2);ws();if(i>=json.Length||json[i++]!=':')throw new Exception("Expected JSON colon");ws();int start=i,depth=0;
            while(i<json.Length){char c=json[i];if(c=='"'){quoted();continue;}if(c=='{'||c=='[')depth++;else if(c=='}'||c==']'){if(depth==0)break;depth--;}else if(c==','&&depth==0)break;i++;}
            if(!set.Contains(key))values.Add(key,json.Substring(start,i-start).Trim());
            ws();if(i>=json.Length)throw new Exception("Invalid serialized JSON value");if(json[i]=='}')break;if(json[i++]!=',')throw new Exception("Expected JSON delimiter");
        }
        return values;
    }
    static bool EqualValues(Dictionary<string,string> a,Dictionary<string,string> b)=>a.Count==b.Count&&a.All(x=>b.TryGetValue(x.Key,out var value)&&value==x.Value);
    static void Run01(bool apply,bool migrationOnly,bool validateOnly=false)
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode){Debug.LogError("Balance tool is Edit Mode only");return;}
        string file=Choose("Select Block01 v1.77 XLSX");if(file=="")return;
        string keep=Choose("Select Block00 v1.00 XLSX (protected manifest)");if(keep=="")return;
        var report=new Report();var protectedFiles=new Dictionary<string,string>(StringComparer.Ordinal);List<Plan> plans=null;
        try {
            string head=Head(report);var r00=new Report();Block00(keep,r00,protectedFiles);report.Lines.AddRange(r00.Lines);report.Errors+=r00.Errors;
            report.Add("Block00 validated="+r00.Same+", errors="+r00.Errors);
            using(var book=new Book(file)) {
                plans=Build(book,protectedFiles,report);
                MigrationAudit(book,plans,protectedFiles,report);
            }
            var targetHashes=new Dictionary<string,string>(StringComparer.Ordinal);foreach(var p in plans)Capture(p.Path,targetHashes);
            // Validate compares actual serialized data with the workbook. All edits in
            // Prepare are staged in SerializedObject only; this path never applies them
            // and never grants or clears Dry Run authorization.
            if(validateOnly) {
                for(int i=0;i<report.Lines.Count;i++)
                    if(report.Lines[i].StartsWith("UPDATE ",StringComparison.Ordinal))
                        report.Lines[i]="DIFF "+report.Lines[i].Substring(7);
                foreach(var p in plans.Where(p=>p.Changed))
                    report.Error("Block01 differs from workbook: "+p.Path);
                if(plans.Count!=Counts.Sum() || report.Same+report.Updated!=Counts.Sum())
                    report.Error("Incomplete Block01 validation; expected "+Counts.Sum()+" target assets");
                CompareSnapshot(targetHashes,report);
                CompareSnapshot(protectedFiles,report);
                report.Add("VALIDATE: read-only; no asset writes, no migration, no Dry Run authorization.");
                return;
            }
            // Require identical source files, exact HEAD and target/protected on-disk contents to the successful dry-run.
            string fingerprint=Fingerprint(new[]{Project,head,Hash(file),Hash(keep)}.Concat(targetHashes.Concat(protectedFiles).OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>x.Key+"="+x.Value)));
            if(!apply){if(!migrationOnly)EditorPrefs.SetString(DryKey,report.Errors==0?fingerprint:"");return;}
            if(report.Errors>0)return;
            if(EditorPrefs.GetString(DryKey,"")!=fingerprint){report.Error("Successful matching Dry Run required; inputs/HEAD/assets changed");return;}
            // Source contract requires independently resolved runtime/validator blockers. Do not equate asset audit with runtime QA.
            if(!EditorUtility.DisplayDialog("TD-025 — prerequisite gate","Confirm only if TD-006, TD-007, TD-016, TD-017, TD-024 and TD-026 applicability and runtime/validator blockers have been reviewed and resolved on this HEAD. Migration references are NOT rewritten. No asset deletion. This confirmation is not QA.","I confirm prerequisites","Cancel")){report.Add("CANCELLED — prerequisite gate");return;}
            if(!EditorUtility.DisplayDialog("Apply Block01?",$"HEAD: {head}\nUpdate {report.Updated} existing assets; preserve {report.Same}. Block00 untouched; no creates, remaps or deletes.\n\nExplicitly authorize writing only whitelisted fields?","Apply changes","Cancel")){report.Add("CANCELLED — no writes");return;}
            CompareSnapshot(protectedFiles,report);CompareSnapshot(targetHashes,report);if(report.Errors!=0)return;
            var changed=plans.Where(p=>p.Changed).ToList();var backup=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            var preserved=changed.ToDictionary(p=>p.Path,p=>ProtectedValues(p.Asset,Allowed(p)),StringComparer.Ordinal);
            foreach(var p in changed){backup.Add(p.Path,File.ReadAllBytes(Full(p.Path)));backup.Add(p.Path+".meta",File.ReadAllBytes(Full(p.Path+".meta")));}
            // Keep a recovery copy outside Assets, including Block00, before touching anything.
            string backupDir=Full("Library/StarFrontierBalanceReports/backup_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
            foreach(string path in targetHashes.Keys.Concat(protectedFiles.Keys).Distinct()){string destination=Path.Combine(backupDir,path);Directory.CreateDirectory(Path.GetDirectoryName(destination));File.Copy(Full(path),destination);}
            report.Add("Recovery backup: "+backupDir);
            try {
                foreach(var p in changed){p.SO.ApplyModifiedPropertiesWithoutUndo();EditorUtility.SetDirty(p.Asset);AssetDatabase.SaveAssetIfDirty(p.Asset);}
                foreach(var p in changed){
                    if(!File.ReadAllBytes(Full(p.Path+".meta")).SequenceEqual(backup[p.Path+".meta"]))throw new Exception("GUID/meta changed "+p.Path);
                    if(!EqualValues(preserved[p.Path],ProtectedValues(p.Asset,Allowed(p))))throw new Exception("Non-whitelisted serialized values changed "+p.Path);
                    if(p.Asset.Id!=p.Id)throw new Exception("ID changed "+p.Path);
                }
                CompareSnapshot(targetHashes.Where(x=>!backup.ContainsKey(x.Key)).ToDictionary(x=>x.Key,x=>x.Value),report);
                CompareSnapshot(protectedFiles,report);
                foreach(var path in protectedFiles.Keys.Where(x=>!x.EndsWith(".meta",StringComparison.Ordinal))){var obj=AssetDatabase.LoadMainAssetAtPath(path);if(obj==null||EditorUtility.IsDirty(obj))report.Error("Protected asset became dirty/missing: "+path);}
                if(report.Errors!=0)throw new Exception("Protected Block00 changed");
                var postIndex=plans.ToDictionary(x=>x.Id,StringComparer.Ordinal);
                foreach(var p in plans){p.SO.Update();p.Changed=false;Prepare(p,postIndex,report);if(p.Changed)throw new Exception("Post-save values differ "+p.Path);}
                report.Add("APPLIED: "+changed.Count+" assets; 0 created/deleted; protected paths unchanged. Post-save whitelist and idempotence verified for current Editor session.");
                EditorPrefs.SetString(DryKey,"");
            }catch(Exception e){
                report.Error("Apply failed, restoring Block01 write set only; Block00 is never written. Backup: "+backupDir+". "+e.Message);
                foreach(var p in plans)p.SO.Update();
                foreach(var kv in backup)File.WriteAllBytes(Full(kv.Key),kv.Value);
                foreach(var p in changed)AssetDatabase.ImportAsset(p.Path,ImportAssetOptions.ForceUpdate);
                CompareSnapshot(targetHashes,report);CompareSnapshot(protectedFiles,report);EditorPrefs.SetString(DryKey,"");
            }
        }catch(Exception e){report.Error(e.ToString());if(!migrationOnly&&!validateOnly)EditorPrefs.SetString(DryKey,"");}
        finally{if(plans!=null)foreach(var p in plans)p.Dispose();report.Save(validateOnly?"Block01_Validate":migrationOnly?"Block01_Migration":apply?"Block01_Apply":"Block01_DryRun");}
    }
}
