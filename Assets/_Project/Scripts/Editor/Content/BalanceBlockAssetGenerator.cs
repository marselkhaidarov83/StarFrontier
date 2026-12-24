// STAR FRONTIER — TD-025 / Balance generator v1.4 / Block00 v1.00 / Block01 v1.77
// Editor only. No external Excel package, no runtime dependency.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

[assembly: InternalsVisibleTo("BalanceGeneratorEditMode")]

public static partial class BalanceBlockAssetGenerator
{
    const string Baseline = "c3eddf8b28218a5da32412ab5ab2b42eab2161cd";
    const string DryKey = "SF.Balance.Block01.DryRun.v177.Bindings";
    const string Root = "Assets/_Project/Content/Configs/";
    const string SourceFolder = "Assets/Editor/StarFrontierBalanceSources";
    static readonly string[] Types = {"HullConfig", "ShipEquipmentConfig", "WeaponConfig", "EquipmentGroupConfig", "WeaponGroupConfig"};
    static readonly int[] Counts = {82, 280, 200, 41, 400};
    static readonly string[] Slots = {"Engine", "FuelTank", "Radar", "Scanner", "RepairDroid", "Grabber", "ShieldGenerator"};
    static readonly string[] HullFields = {"MaximumHullMin", "MaximumHullMax", "TurnRadius", "WeaponSlotCount", "AvailableComponentSlots", "CargoCapacityMin", "CargoCapacityMax"};
    static readonly string[] EquipFields = {"Slot", "MaximumDurability", "CargoSizeMin", "CargoSizeMax", "cargoSize", "SpeedMin", "SpeedMax", "EngineRangeMin", "EngineRangeMax", "FuelCapacityMin", "FuelCapacityMax", "RadarRangeMin", "RadarRangeMax", "ScannerRangeMin", "ScannerRangeMax", "RepairPerCycleMin", "RepairPerCycleMax", "GrabberStrengthMin", "GrabberStrengthMax", "GrabberRangeMin", "GrabberRangeMax", "ShieldMin", "ShieldMax"};
    static readonly string[] WeaponFields = {"baseDamageMin", "baseDamageMax", "rangeMin", "rangeMax", "cargoSizeMin", "cargoSizeMax", "maximumDurability", "usesAmmo", "maxAmmoChargesMin", "maxAmmoChargesMax"};
    static string Project => Directory.GetParent(Application.dataPath).FullName;
    static string Full(string path) => Path.Combine(Project, path);
    internal sealed class Report
    {
        public readonly List<string> Lines = new List<string>();
        public int Errors, Updated, Same, Missing, Migration, BindingUpdates, Created, Held;
        public int ModelRows, ModelMatches, ModelDifferences, ModelMissing, ModelExtra;
        public void Add(string s) => Lines.Add(s);
        public void Error(string s) { Errors++; Add("ERROR " + s); }
        public string Summary(string mode) => mode=="Block01_Validate"
            ? $"{mode}: {(Errors==0 && Updated==0 && Same==1003 && BindingUpdates==0 ? "PASS" : "FAIL")}, errors={Errors}, mismatched_assets={Updated}, matched_assets={Same}, binding_changes={BindingUpdates}, missing={Missing}, migration={Migration}"
            : $"{mode}: errors={Errors}, create={Created}, planned_update={Updated}, unchanged={Same}, binding_changes={BindingUpdates}, missing={Missing}, migration={Migration}, held={Held}";

        public string Save(string mode)
        {
            var dir = Full("Library/StarFrontierBalanceReports"); Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" + mode + ".txt");
            string summary = Summary(mode);
            File.WriteAllLines(path, new[]{summary}.Concat(Lines), new UTF8Encoding(false));
            if (Errors > 0) Debug.LogError(summary + "\n" + path); else Debug.Log(summary + "\n" + path);
            return path;
        }
    }
    internal sealed class Row
    {
        public string Context;
        public Dictionary<string,string> Cells;
        public string Get(string name) { if (!Cells.TryGetValue(name, out var s)) throw new Exception(Context + ": missing column " + name); return s; }
        public string Need(string name) { string s = Get(name); if (string.IsNullOrWhiteSpace(s)) throw new Exception(Context + ": empty " + name); return s; }
        public int Int(string name)
        {
            string value = Need(name);
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int integer))
                return integer;
            if (decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number) &&
                number >= int.MinValue && number <= int.MaxValue && number == decimal.Truncate(number))
                return (int)number;
            throw new InvalidDataException(Context + ": invalid integer " + name);
        }
    }
    // OOXML reader: uses workbook relationships, shared/inline strings; no formula evaluation.
    internal sealed class Book : IDisposable
    {
        readonly ZipArchive zip;
        readonly string fileName;
        readonly Dictionary<string,string> sheets = new Dictionary<string,string>(StringComparer.Ordinal);
        readonly List<string> shared = new List<string>();
        static readonly XNamespace X = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        static readonly XNamespace P = "http://schemas.openxmlformats.org/package/2006/relationships";
        XDocument Doc(string path) { var e = zip.GetEntry(path) ?? throw new Exception("Missing OOXML part " + path); using(var s=e.Open()) return XDocument.Load(s); }
        public Book(string path)
        {
            fileName = Path.GetFileName(path);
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
        public string ReadCell(string sheet, string address)
        {
            if (!sheets.TryGetValue(sheet, out string path))
                throw new InvalidDataException($"{fileName}: missing required sheet '{sheet}'.");
            var cell = Doc(path).Descendants(X + "c").Single(element => (string)element.Attribute("r") == address);
            return (string)cell.Attribute("t") switch
            {
                "s" => shared[int.Parse((string)cell.Element(X + "v"), CultureInfo.InvariantCulture)],
                "inlineStr" => string.Concat(cell.Descendants(X + "t").Select(element => element.Value)),
                _ => (string)cell.Element(X + "v") ?? ""
            };
        }

        public List<Row> Read(string name, string headerRow = null, string[] cachedColumns = null,
            bool allowBlankFormulaCache = false)
        {
            if (!sheets.TryGetValue(name, out string sheetPath))
                throw new InvalidDataException($"{fileName}: missing required sheet '{name}'.");

            var data=Doc(sheetPath).Descendants(X+"sheetData").Single();
            var raw=new List<Dictionary<string,string>>(); var numbers=new List<string>();
            foreach(var r in data.Elements(X+"row")) {
                var d=new Dictionary<string,string>();
                foreach(var c in r.Elements(X+"c")) {
                    string col=new string(((string)c.Attribute("r")).TakeWhile(char.IsLetter).ToArray());
                    string type=(string)c.Attribute("t"), v=(string)c.Element(X+"v")??"";
                    if(c.Element(X+"f")!=null) {
                        if (cachedColumns != null && raw.Count > 0 &&
                            raw[0].TryGetValue(col, out string header) && cachedColumns.Contains(header))
                        {
                            bool cachedNumber = (type == null || type == "n") &&
                                double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double result) &&
                                !double.IsNaN(result) && !double.IsInfinity(result);
                            if (!cachedNumber && !(allowBlankFormulaCache && type == "str" && v.Length == 0))
                                throw new InvalidDataException(name + "!" + (string)c.Attribute("r") + ": missing numeric cache");
                            d.Add(col, v);
                            continue;
                        }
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
            int headerIndex = headerRow == null ? 0 : numbers.IndexOf(headerRow);
            if (headerIndex < 0 || headerIndex >= raw.Count)
                throw new InvalidDataException($"{fileName}: missing header in sheet '{name}'.");

            var headers=raw[headerIndex].Where(x=>!string.IsNullOrWhiteSpace(x.Value)).ToDictionary(x=>x.Key,x=>x.Value);
            if(headers.Values.Distinct().Count()!=headers.Count) throw new Exception("Duplicate headers "+name);
            return raw.Skip(headerIndex + 1).Select((d,i)=>new Row{Context=name+"!"+numbers[headerIndex + 1 + i],Cells=headers.ToDictionary(h=>h.Value,h=>d.TryGetValue(h.Key,out var value)?value:"")}).ToList();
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
    internal static void Capture(string path, Dictionary<string,string> snapshot)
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
    static readonly string[] SectorMapPriceFields =
    {
        nameof(SectorConfig.UseBalanceMapPrice), nameof(SectorConfig.MapCredits),
        nameof(SectorConfig.MapAstralites), nameof(SectorConfig.MapDiamonds)
    };

    static bool SectorDiffIsOnlyBalanceFields(string path)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(path,
                @"\AAssets/_Project/Content/Configs/Galaxy/Sectors/[a-zA-Z0-9_]+\.asset\z"))
            return false;

        var balanceField = new System.Text.RegularExpressions.Regex(
            @"\A  (?:(?:" + string.Join("|", SectorMapPriceFields) + @"): [0-9]+|" +
            @"(?:protectedFromFactionWar|isEnemyAtStart|isEnemyOwnedAtStart): [01]|" +
            @"(?:enemyFactionAtStart|initialEnemyFactionId): [a-zA-Z0-9_]*)\z");
        var baseline = GitCheck("show", Baseline + ":" + path).Replace("\r\n", "\n").Split('\n');
        var current = File.ReadAllText(Full(path)).Replace("\r\n", "\n").Split('\n');
        return baseline.Where(line => !balanceField.IsMatch(line))
            .SequenceEqual(current.Where(line => !balanceField.IsMatch(line)), StringComparer.Ordinal);
    }

    static bool DiffIsOnlyModelParameters(string path, string[] modelFields)
    {
        IEnumerable<string> ProtectedLines(string yaml)
        {
            string[] lines = yaml.Replace("\r\n", "\n").Split('\n');
            bool insideModelParameters = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (modelFields.Any(field => line.StartsWith("  " + field + ":", StringComparison.Ordinal)))
                {
                    insideModelParameters = true;
                    continue;
                }
                if (insideModelParameters && (line.StartsWith("  - ", StringComparison.Ordinal) ||
                                              line.StartsWith("    ", StringComparison.Ordinal)))
                    continue;
                insideModelParameters = false;
                // Unity may reflow and Unicode-escape these strings when reserializing an asset.
                if (line.StartsWith("  displayName: \"", StringComparison.Ordinal) ||
                    line.StartsWith("  description: \"", StringComparison.Ordinal))
                {
                    int separator = line.IndexOf('"');
                    string value = line.Substring(separator + 1);
                    while (!value.EndsWith("\"", StringComparison.Ordinal) && i + 1 < lines.Length &&
                           lines[i + 1].StartsWith("    ", StringComparison.Ordinal))
                        value += " " + lines[++i].TrimStart();
                    if (value.EndsWith("\"", StringComparison.Ordinal))
                    {
                        yield return line.Substring(0, separator) +
                            System.Text.RegularExpressions.Regex.Unescape(value.Substring(0, value.Length - 1));
                        continue;
                    }
                    throw new InvalidDataException("Malformed quoted text in protected asset: " + path);
                }
                yield return line;
            }
        }

        return ProtectedLines(GitCheck("show", Baseline + ":" + path))
            .SequenceEqual(ProtectedLines(File.ReadAllText(Full(path))), StringComparer.Ordinal);
    }

    static bool HasOnlyAllowedBlock00Changes(string path, string type)
    {
        if (type == nameof(SectorConfig))
            return SectorDiffIsOnlyBalanceFields(path);
        if (type == nameof(GalaxyConfig) && path == Root + "Galaxy/galaxyConfig_01.asset")
            return DiffIsOnlyModelParameters(path, new[]
            {
                nameof(GalaxyConfig.PopulationModelParameters), nameof(GalaxyConfig.EconomyModelParameters),
                nameof(GalaxyConfig.ModeledWearRules), nameof(GalaxyConfig.ModeledWearResourceByLevel),
                nameof(GalaxyConfig.ModeledLootRules), nameof(GalaxyConfig.ModeledScienceByGalaxyLevel),
                nameof(GalaxyConfig.ModeledEconomyRules)
            });
        return type == nameof(ResearchTreeConfig) && path == Root + "Research/research_tree_galaxy.asset" &&
            DiffIsOnlyModelParameters(path, new[] { nameof(ResearchTreeConfig.ResearchModelParameters) });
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
                    if(changed.Contains(protectedPath) &&
                        !(protectedPath == path && HasOnlyAllowedBlock00Changes(path, type)))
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
    internal sealed class Plan : IDisposable
    {
        public Row Row; public string Type, Id, Path; public BaseConfig Asset; public SerializedObject SO; public bool Changed;
        public string[] BindingFields;
        public Action<Plan, Report> PrepareBinding;
        public bool Create;
        public void Dispose()
        {
            SO?.Dispose();
            if (Create && Asset != null && !EditorUtility.IsPersistent(Asset))
                Object.DestroyImmediate(Asset);
        }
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
        if (p.PrepareBinding != null)
        {
            p.PrepareBinding(p, report);
            return;
        }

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
            PreparePlans(plans, index, report);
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
    static Dictionary<string, BaseConfig> MigrationAudit(Book book, List<Plan> plans, Dictionary<string,string> protectedFiles, Report report)
    {
        var rows=book.Read("Migration");if(rows.Count!=240)report.Error("Migration: expected 240 rows, got "+rows.Count);
        var targets=plans.ToDictionary(p=>p.Id,StringComparer.Ordinal);var ids=new HashSet<string>(StringComparer.Ordinal);var oldPaths=new HashSet<string>(StringComparer.Ordinal);var tokens=new Dictionary<string,string>(StringComparer.Ordinal);
        var mappings = new Dictionary<string, BaseConfig>(StringComparer.Ordinal);
        foreach(var row in rows)try {
            string type=row.Need("configType"),old=row.Need("oldID"),target=row.Need("targetID"),path=row.Need("oldPath"),newPath=row.Need("targetPath");CheckPath(path);CheckPath(newPath);
            if(!ids.Add(old)||!oldPaths.Add(path)||old==target||targets.ContainsKey(old)||protectedFiles.ContainsKey(path)||row.Need("action")!="REMAP_BEFORE_DELETE")throw new Exception("Invalid migration row "+old);
            var p=Resolve(targets,target,type);if(p.Path!=newPath)throw new Exception("Migration target path mismatch "+target);
            var a=AssetDatabase.LoadMainAssetAtPath(path) as BaseConfig;
            if(a!=null){if(a.Id!=old||a.GetType().Name!=type||!File.Exists(Full(path+".meta")))throw new Exception("Legacy ID/type/meta mismatch: "+path);string guid=AssetDatabase.AssetPathToGUID(path);if(string.IsNullOrEmpty(guid))throw new Exception("Missing legacy GUID: "+path);tokens.Add(guid,old);}
            else {report.Add("REVIEW legacy asset absent: "+path);if(File.Exists(Full(path))||File.Exists(Full(path+".meta")))report.Error("Legacy path exists but asset cannot load: "+path);}
            tokens.Add(old,old);mappings.Add(old,p.Asset);report.Migration++;report.Add("MIGRATION "+old+" -> "+target);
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
        report.Add($"Migration candidates={hits}, protected candidates={protectedHits}. This scan is read-only. Asset deletion and save migration are outside the write set.");
        return mappings;
    }
    static string FindSource(string block, Report report)
    {
        bool isBlock00 = block == "Block00";
        string version = block switch
        {
            "Block00" => "Block00 v1.00",
            "Block01" => "Block01 Assets v1.77",
            "Block02" => "Block02 Assets v1.00",
            "Block03" => "Block03 Assets v1.00",
            "Block04" => "1.00 RC1",
            "Block05" => "v1.77 RC1",
            "Block06" => "1.78 RC1",
            "Block07" => "B07 v1.00 RC",
            _ => throw new ArgumentOutOfRangeException(nameof(block))
        };
        string prefix = $"STAR_FRONTIER_{block}_Assets_";
        string directory = Full(SourceFolder);
        var matches = new List<string>();

        if (Directory.Exists(directory))
        {
            foreach (string path in Directory.EnumerateFiles(directory, prefix + "*.xlsx").OrderBy(path => path, StringComparer.Ordinal))
            {
                string name = Path.GetFileName(path);
                try
                {
                    using var book = new Book(path);
                    string actualVersion;
                    switch (block)
                    {
                        case "Block04": actualVersion = book.ReadCell("00 Свод", "B2"); break;
                        case "Block05": actualVersion = book.ReadCell("B05 Свод", "B2").Split('•')[0]; break;
                        case "Block06": actualVersion = book.ReadCell("B06 Свод", "B2"); break;
                        case "Block07": actualVersion = book.ReadCell("README", "B2").Split('/')[0]; break;
                        default:
                            var rows = book.Read("00 Пакет", isBlock00 ? "3" : null);
                            var versionRow = rows.Single(row => row.Get(isBlock00 ? "Параметр" : "Раздел") ==
                                (isBlock00 ? "Версия выгрузки" : "Версия"));
                            actualVersion = versionRow.Need(isBlock00 ? "Значение" : "Содержание").Split('•')[0];
                            break;
                    }
                    if (actualVersion.Trim() == version)
                        matches.Add(path);
                    else
                        report.Add($"SKIP SOURCE {name}: {actualVersion}");
                }
                catch (Exception e)
                {
                    report.Add($"SKIP SOURCE {name}: {e.Message}");
                }
            }
        }

        if (matches.Count == 1)
        {
            report.Add("SOURCE " + SourceFolder + "/" + Path.GetFileName(matches[0]));
            return matches[0];
        }

        if (matches.Count == 0)
            report.Error($"No workbook with package version '{version}' found in {SourceFolder}.");
        else
            report.Error($"Multiple workbooks with package version '{version}': {string.Join(", ", matches.Select(Path.GetFileName))}.");

        return null;
    }

    internal enum Operation
    {
        Block00_Validate, Block01_DryRun, Block01_Apply, Block01_Validate,
        Block02_DryRun, Block02_Apply, Block02_Validate, Block03_DryRun, Block03_Apply, Block03_Validate,
        Block04_DryRun, Block04_Apply, Block04_Validate, Block05_DryRun, Block05_Apply, Block05_Validate,
        Block06_DryRun, Block06_Apply, Block06_Validate, Block07_DryRun, Block07_Apply, Block07_Validate,
        AllBlocks_Validate
    }

    internal static void Run(Operation operation, Report report)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            report.Error("Генератор запускается только в режиме редактирования Unity.");
            return;
        }

        switch (operation)
        {
            case Operation.AllBlocks_Validate: ValidateAllBlocks(report); break;
            case Operation.Block00_Validate: CheckBlock00(report); break;
            case Operation.Block01_DryRun: CheckBlock01(Block01Mode.DryRun, report); break;
            case Operation.Block01_Apply: CheckBlock01(Block01Mode.Apply, report); break;
            case Operation.Block01_Validate: CheckBlock01(Block01Mode.Validate, report); break;
            case Operation.Block02_DryRun:
            case Operation.Block02_Apply:
            case Operation.Block02_Validate:
                RunBlock02(operation, report);
                break;
            case Operation.Block03_DryRun:
            case Operation.Block03_Apply:
            case Operation.Block03_Validate:
                RunBlock03(operation, report);
                break;
            default:
                RunProductiveBalance(operation, report);
                break;
        }
    }

    static void ValidateAllBlocks(Report report)
    {
        var commands = new[]
        {
            Operation.Block00_Validate, Operation.Block01_Validate, Operation.Block02_Validate,
            Operation.Block03_Validate, Operation.Block04_Validate, Operation.Block05_Validate,
            Operation.Block06_Validate, Operation.Block07_Validate
        };
        var details = new List<string>();
        report.Add("СВОДКА 00–07: число совпадений по ассетам суммируется по блокам.");
        foreach (var command in commands)
        {
            var result = new Report();
            try
            {
                Run(command, result);
            }
            catch (Exception exception)
            {
                result.Error(exception.ToString());
            }
            report.Errors += result.Errors;
            report.Updated += result.Updated;
            report.Same += result.Same;
            report.Missing += result.Missing;
            report.Migration += result.Migration;
            report.BindingUpdates += result.BindingUpdates;
            report.Created += result.Created;
            report.Held += result.Held;
            report.ModelRows += result.ModelRows;
            report.ModelMatches += result.ModelMatches;
            report.ModelDifferences += result.ModelDifferences;
            report.ModelMissing += result.ModelMissing;
            report.ModelExtra += result.ModelExtra;
            report.Add("СВОДКА " + result.Summary(command.ToString()));
            details.AddRange(result.Lines.Select(line =>
                line.StartsWith("ERROR ", StringComparison.Ordinal)
                    ? $"ERROR [{command}] {line.Substring(6)}"
                    : line));
        }
        report.Add($"СВОДКА листов «Параметры для ассетов»: задано={report.ModelRows}, " +
            $"совпало={report.ModelMatches}, отличается={report.ModelDifferences}, " +
            $"отсутствует={report.ModelMissing}, лишних={report.ModelExtra}.");
        report.Lines.AddRange(details);
    }

    static void CheckBlock00(Report report)
    {
        string file = FindSource("Block00", report);
        if (file != null)
        {
            try
            {
                Head(report);
                Block00(file, report, new Dictionary<string, string>(StringComparer.Ordinal));
            }
            catch (Exception e)
            {
                report.Error(e.ToString());
            }
        }
    }
    enum Block01Mode { DryRun, Apply, Validate }
    static string[] Allowed(Plan p)
    {
        if (p.BindingFields != null)
            return p.BindingFields;
        switch(p.Type){case "HullConfig":return p.Row.Int("Level")==0?Array.Empty<string>():HullFields;case "ShipEquipmentConfig":return EquipFields.Where(f=>f!="MaximumDurability"||p.Row.Get(f)!="").ToArray();case "WeaponConfig":return WeaponFields;case "EquipmentGroupConfig":return new[]{"Level","slotGroups"};case "WeaponGroupConfig":return new[]{"enemyFaction","weaponCount","weaponConfigs"};default:throw new Exception(p.Type);}
    }
    static Dictionary<string, uint> ProtectedValues(Object asset, string[] allowed)
    {
        var allowedFields = new HashSet<string>(allowed, StringComparer.Ordinal);
        var values = new Dictionary<string, uint>(StringComparer.Ordinal);

        // Use the same property paths for the whitelist and the verification.
        // A property's content hash also covers nested values and arrays.
        using var serialized = new SerializedObject(asset);
        using var property = serialized.GetIterator();
        if (property.Next(true))
        {
            do
            {
                if (!allowedFields.Contains(property.propertyPath))
                    values.Add(property.propertyPath, property.contentHash);
            } while (property.Next(false));
        }

        return values;
    }

    static void VerifyProtectedValues(Plan plan, Dictionary<string, uint> before)
    {
        var after = ProtectedValues(plan.Asset, Allowed(plan));
        foreach (var field in before)
        {
            if (!after.TryGetValue(field.Key, out var value) || value != field.Value)
                throw new Exception("Non-whitelisted property changed: " + plan.Path + " / " + field.Key);
        }

        if (after.Count != before.Count)
            throw new Exception("Non-whitelisted property added: " + plan.Path);
    }

    static void CheckBlock01(Block01Mode mode, Report report)
    {
        string file = FindSource("Block01", report);
        string keep = FindSource("Block00", report);

        if (file != null && keep != null)
            Run01(file, keep, mode, report, ConfirmApply);
        else if (mode == Block01Mode.DryRun || mode == Block01Mode.Apply)
            EditorPrefs.DeleteKey(DryKey);

    }

    static bool ConfirmApply(string head, Report report)
    {
        // Runtime/validator prerequisites are reviewed independently of the asset audit.
        if (!EditorUtility.DisplayDialog("TD-025 — prerequisite gate",
            "Confirm only if the applicable import prerequisites for TD-006, TD-007, TD-016, TD-017, TD-024 and TD-026 have been reviewed on this HEAD. Start and market bindings are included in this import. Existing saves and runtime behavior are verified after import. No assets are deleted.",
            "I confirm prerequisites", "Cancel"))
        {
            report.Add("CANCELLED — prerequisite gate");
            return false;
        }

        if (EditorUtility.DisplayDialog("Apply Block01?",
            $"HEAD: {head}\nОбновить конфиги баланса: {report.Updated}. Обновить стартовый конфиг и профили рынка: {report.BindingUpdates}.\n\nИзменения будут сохранены с резервной копией.",
            "Apply changes", "Cancel"))
            return true;

        report.Add("CANCELLED — no writes");
        return false;
    }

    static void Run01(string file, string keep, Block01Mode mode, Report report, Func<string, Report, bool> confirmApply)
    {
        var protectedFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        List<Plan> plans = null;
        try {
            string inputHash = Hash(file);
            string manifestHash = Hash(keep);
            string head=Head(report);var r00=new Report();Block00(keep,r00,protectedFiles);report.Lines.AddRange(r00.Lines);report.Errors+=r00.Errors;
            report.Add("Block00 validated="+r00.Same+", errors="+r00.Errors);
            var targetHashes = new Dictionary<string, string>(StringComparer.Ordinal);
            using(var book=new Book(file)) {
                plans=Build(book,protectedFiles,report);
                var mappings = MigrationAudit(book, plans, protectedFiles, report);
                if (report.Errors == 0)
                    BuildGameBindings(plans, mappings, protectedFiles, targetHashes, report);
            }
            foreach (var p in plans)
                Capture(p.Path, targetHashes);
            if (inputHash != Hash(file) || manifestHash != Hash(keep))
                throw new IOException("Workbook changed while the Block01 plan was being built");

            // Validate compares actual serialized data with the workbook. All edits in
            // Prepare are staged in SerializedObject only; this path never applies them
            // and never grants or clears Dry Run authorization.
            if(mode == Block01Mode.Validate) {
                ValidatePlans(plans.Where(p => p.PrepareBinding == null).ToList(), Counts.Sum(), report);
                foreach (var plan in plans.Where(p => p.PrepareBinding != null && p.Changed))
                    report.Error("Game binding differs from Block01: " + plan.Path);
                CompareSnapshot(targetHashes,report);
                CompareSnapshot(protectedFiles,report);
                report.Add("VALIDATE: read-only; no asset writes, no migration, no Dry Run authorization.");
                return;
            }
            string fingerprint = CreateFingerprintFromHashes(head, inputHash, manifestHash, targetHashes, protectedFiles);
            if (mode == Block01Mode.DryRun)
            {
                EditorPrefs.SetString(DryKey, report.Errors == 0 ? fingerprint : "");
                return;
            }

            if (!CanApply(report, EditorPrefs.GetString(DryKey, ""), fingerprint) || !confirmApply(head, report))
                return;

            CompareSnapshot(protectedFiles, report);
            CompareSnapshot(targetHashes, report);
            if (report.Errors != 0)
                return;

            if (!CanApply(report, fingerprint, CreateFingerprint(GitCheck("rev-parse", "HEAD").Trim(), file, keep, targetHashes, protectedFiles)))
                return;

            EditorPrefs.DeleteKey(DryKey);
            string backupDir = Full("Library/StarFrontierBalanceReports/backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
            ApplyPlans(plans, targetHashes, protectedFiles, backupDir, report, AssetDatabase.SaveAssetIfDirty);
        }
        catch (Exception e)
        {
            report.Error(e.ToString());
            if (mode == Block01Mode.DryRun || mode == Block01Mode.Apply)
                EditorPrefs.DeleteKey(DryKey);
        }
        finally
        {
            if (plans != null)
                foreach (var plan in plans)
                    plan.Dispose();
        }
    }

    internal static void PreparePlans(List<Plan> plans, Dictionary<string, Plan> index, Report report)
    {
        foreach (var plan in plans)
        {
            try
            {
                Prepare(plan, index, report);
                if (plan.Changed)
                    report.Updated++;
                else
                    report.Same++;
            }
            catch (Exception e)
            {
                report.Error(plan.Row.Context + " / " + plan.Id + ": " + e.Message);
            }
        }
    }

    internal static void ValidatePlans(List<Plan> plans, int expectedCount, Report report)
    {
        for(int i=0;i<report.Lines.Count;i++)
            if(report.Lines[i].StartsWith("UPDATE ",StringComparison.Ordinal))
                report.Lines[i]="DIFF "+report.Lines[i].Substring(7);
        foreach(var p in plans.Where(p=>p.Changed))
            report.Error("Block01 differs from workbook: "+p.Path);
        if(plans.Count!=expectedCount || report.Same+report.Updated!=expectedCount)
            report.Error("Incomplete Block01 validation; expected "+expectedCount+" target assets");
    }

    internal static string CreateFingerprint(string head, string file, string keep,
        Dictionary<string, string> targetHashes, Dictionary<string, string> protectedFiles)
    {
        return CreateFingerprintFromHashes(head, Hash(file), Hash(keep), targetHashes, protectedFiles);
    }

    static string CreateFingerprintFromHashes(string head, string inputHash, string manifestHash,
        Dictionary<string, string> targetHashes, Dictionary<string, string> protectedFiles)
    {
        return Fingerprint(new[] { Project, head, inputHash, manifestHash }.Concat(
            targetHashes.Concat(protectedFiles).OrderBy(entry => entry.Key, StringComparer.Ordinal)
                .Select(entry => entry.Key + "=" + entry.Value)));
    }

    internal static bool CanApply(Report report, string approvedFingerprint, string fingerprint)
    {
        if (report.Errors != 0)
            return false;
        if (!string.IsNullOrEmpty(approvedFingerprint) && approvedFingerprint == fingerprint)
            return true;

        report.Error("Successful matching Dry Run required; inputs/HEAD/assets changed");
        return false;
    }

    internal static void ApplyPlans(List<Plan> plans, Dictionary<string, string> targetHashes,
        Dictionary<string, string> protectedFiles, string backupDir, Report report, Action<Object> saveAsset)
    {
        if (report.Errors != 0)
            return;

        var changed = plans.Where(plan => plan.Changed).ToList();
        var existing = changed.Where(plan => !plan.Create).ToList();
        var backup = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var preserved = existing.ToDictionary(plan => plan.Path,
            plan => ProtectedValues(plan.Asset, Allowed(plan)), StringComparer.Ordinal);
        var originalValues = existing.ToDictionary(plan => plan.Path,
            plan => EditorJsonUtility.ToJson(plan.Asset), StringComparer.Ordinal);
        var applied = new List<Plan>();
        var created = new List<Plan>();
        foreach (var plan in existing)
        {
            backup.Add(plan.Path, File.ReadAllBytes(Full(plan.Path)));
            backup.Add(plan.Path + ".meta", File.ReadAllBytes(Full(plan.Path + ".meta")));
        }

        // Keep a recovery copy outside Assets, including Block00, before touching anything.
        foreach (string path in targetHashes.Keys.Concat(protectedFiles.Keys).Distinct())
        {
            string destination = Path.Combine(backupDir, path);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.Copy(Full(path), destination);
        }

        report.Add("Recovery backup: " + backupDir);
        try
        {
            foreach (var plan in changed.Where(plan => plan.Create))
            {
                EnsureNewAssetPath(plan.Path);
                created.Add(plan);
                plan.SO.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.CreateAsset(plan.Asset, plan.Path);
                saveAsset(plan.Asset);
                string guid = AssetDatabase.AssetPathToGUID(plan.Path);
                if (AssetDatabase.LoadMainAssetAtPath(plan.Path) != plan.Asset ||
                    string.IsNullOrEmpty(guid) || AssetDatabase.GUIDToAssetPath(guid) != plan.Path ||
                    !File.Exists(Full(plan.Path + ".meta")) || plan.Asset.Id != plan.Id)
                    throw new Exception("New asset registration failed: " + plan.Path);
            }

            foreach (var plan in existing)
            {
                applied.Add(plan);
                if (created.Count > 0 && plan.Asset is PopulationConfig)
                {
                    // Resolve the links again after the new station rules become persistent assets.
                    plan.SO.Update();
                    plan.PrepareBinding(plan, report);
                }
                plan.SO.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(plan.Asset);
                saveAsset(plan.Asset);
            }

            foreach (var plan in existing)
            {
                string meta = plan.Path + ".meta";
                if (EditorUtility.IsDirty(plan.Asset))
                    throw new Exception("Asset was not saved: " + plan.Path);
                if (!File.ReadAllBytes(Full(meta)).SequenceEqual(backup[meta]))
                    throw new Exception("GUID/meta changed " + plan.Path);
                VerifyProtectedValues(plan, preserved[plan.Path]);
                if (plan.Asset.Id != plan.Id)
                    throw new Exception("ID changed " + plan.Path);
            }

            CompareSnapshot(targetHashes.Where(entry => !backup.ContainsKey(entry.Key))
                .ToDictionary(entry => entry.Key, entry => entry.Value), report);
            CompareSnapshot(protectedFiles, report);
            foreach (string path in protectedFiles.Keys.Where(path => !path.EndsWith(".meta", StringComparison.Ordinal)))
            {
                var asset = AssetDatabase.LoadMainAssetAtPath(path);
                if (asset == null || EditorUtility.IsDirty(asset))
                    report.Error("Protected asset became dirty/missing: " + path);
            }

            if (report.Errors != 0)
                throw new Exception("Protected or unchanged asset changed");

            var postIndex = plans.ToDictionary(plan => plan.Id, StringComparer.Ordinal);
            foreach (var plan in plans)
            {
                plan.SO.Update();
                plan.Changed = false;
                Prepare(plan, postIndex, report);
                if (plan.Changed)
                    throw new Exception("Post-save values differ " + plan.Path);
            }

            report.Add($"APPLIED: {existing.Count} updated, {created.Count} created; post-save verification passed.");
        }
        catch (Exception e)
        {
            report.Error("Apply failed; restoring files from " + backupDir + ". " + e.Message);
            foreach (var entry in backup)
                File.WriteAllBytes(Full(entry.Key), entry.Value);
            foreach (var plan in applied)
            {
                // A failed save can leave the asset dirty in memory even when its file
                // already matches the backup. Importing that file alone may keep the cached value.
                EditorJsonUtility.FromJsonOverwrite(originalValues[plan.Path], plan.Asset);
                EditorUtility.ClearDirty(plan.Asset);
                AssetDatabase.ImportAsset(plan.Path, ImportAssetOptions.ForceUpdate);
            }
            foreach (var plan in created)
                if ((File.Exists(Full(plan.Path)) || File.Exists(Full(plan.Path + ".meta"))) &&
                    !AssetDatabase.DeleteAsset(plan.Path))
                    report.Error("Rollback could not delete new asset: " + plan.Path);
            foreach (var plan in plans)
                if (plan.Asset != null)
                    plan.SO.Update();
            CompareSnapshot(targetHashes, report);
            CompareSnapshot(protectedFiles, report);
        }
    }
}
