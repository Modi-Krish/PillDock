// Writes C++ definitions for the Windows interfaces listed in wanted.txt, read from the metadata Windows ships with.
using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;

var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WinMetadata");
var types = new Dictionary<string, (MetadataReader r, TypeDefinition t)>();
var keep = new List<PEReader>();
foreach (var f in Directory.GetFiles(dir, "*.winmd"))
{
    var pe = new PEReader(new MemoryStream(File.ReadAllBytes(f))); keep.Add(pe); var r = pe.GetMetadataReader();
    foreach (var h in r.TypeDefinitions) { var t = r.GetTypeDefinition(h); types[r.GetString(t.Namespace) + "." + r.GetString(t.Name)] = (r, t); }
}
var forwards = new SortedSet<string>(); var structs = new List<string>(); var structDone = new HashSet<string>();
var body = new StringBuilder(); Names names = null; names = new Names(types, forwards, NeedStruct);

foreach (var line in File.ReadAllLines(args[0]))
{
    var full = line.Trim(); if (full == "" || full.StartsWith("#")) continue;
    if (!types.TryGetValue(full, out var x)) { Console.Error.WriteLine("NOT FOUND " + full); Environment.ExitCode = 1; continue; }
    var (r, t) = x; string name = r.GetString(t.Name); bool isDelegate = Names.Base(r, t) == "MulticastDelegate";
    body.AppendLine($"struct {name} : {(isDelegate ? "IUnknown" : "IInspectable")} {{ // {full}");
    body.AppendLine($"  static constexpr GUID iid = {Guid(r, t)};");
    foreach (var mh in t.GetMethods())
    {
        var m = r.GetMethodDefinition(mh); string mn = r.GetString(m.Name); if (mn == ".ctor") continue;
        foreach (var ah in m.GetCustomAttributes()) { var a = r.GetCustomAttribute(ah); if (Names.AttributeName(r, a) == "OverloadAttribute") { var b = r.GetBlobReader(a.Value); b.ReadUInt16(); mn = b.ReadSerializedString(); } }
        var sig = m.DecodeSignature(names, null); var ps = new List<string>(); int i = 0;
        foreach (var p in sig.ParameterTypes)
        {
            string pt = p; if (pt.EndsWith("[]&")) { ps.Add($"UINT32* n{i}"); pt = pt[..^3] + "**"; }
            else if (pt.EndsWith("[]")) { ps.Add($"UINT32 n{i}"); pt = pt[..^2] + "*"; }
            else if (pt.EndsWith("&") ) pt = pt[..^1] + "*";
            ps.Add($"{pt} a{i++}");
        }
        if (sig.ReturnType != "void") ps.Add((sig.ReturnType.EndsWith("[]") ? $"UINT32* n, {sig.ReturnType[..^2]}**" : sig.ReturnType + "*") + " out");
        body.AppendLine($"  virtual HRESULT STDMETHODCALLTYPE {mn}({string.Join(", ", ps)}) = 0;");
    }
    body.AppendLine("};");
}
var o = new StringBuilder("// Made by tools/abi from the metadata of Windows. Don't edit.\n#pragma once\n#include <windows.h>\n#include <inspectable.h>\nnamespace abi {\nstruct Vector2 { float X, Y; }; struct Vector3 { float X, Y, Z; }; struct Vector4 { float X, Y, Z, W; }; struct Quaternion { float X, Y, Z, W; };\nstruct Matrix3x2 { float M[6]; }; struct Matrix4x4 { float M[16]; };\n");
foreach (var f in forwards) o.AppendLine($"struct {f};");
foreach (var s in structs) o.AppendLine(s);
o.Append(body).AppendLine("}"); File.WriteAllText(args[1], o.ToString().Replace("\r", ""));
Console.WriteLine($"{structs.Count} structs, {forwards.Count} names");

void NeedStruct(string full)
{
    if (!structDone.Add(full)) return; var (r, t) = types[full]; var fields = new List<string>();
    foreach (var fh in t.GetFields()) { var f = r.GetFieldDefinition(fh); fields.Add($"{f.DecodeSignature(names, null)} {r.GetString(f.Name)};"); }
    structs.Add($"struct {r.GetString(t.Name)} {{ {string.Join(" ", fields)} }};");
}
static string Guid(MetadataReader r, TypeDefinition t)
{
    foreach (var ah in t.GetCustomAttributes())
    {
        var a = r.GetCustomAttribute(ah); if (Names.AttributeName(r, a) != "GuidAttribute") continue;
        var b = r.GetBlobReader(a.Value); b.ReadUInt16(); uint d1 = b.ReadUInt32(); ushort d2 = b.ReadUInt16(), d3 = b.ReadUInt16(); var rest = b.ReadBytes(8);
        return $"{{0x{d1:x8},0x{d2:x4},0x{d3:x4},{{{string.Join(",", rest.Select(z => $"0x{z:x2}"))}}}}}";
    }
    return "{}";
}

class Names : ISignatureTypeProvider<string, object>
{
    readonly Dictionary<string, (MetadataReader r, TypeDefinition t)> types; readonly SortedSet<string> forwards; readonly Action<string> needStruct;
    public Names(Dictionary<string, (MetadataReader, TypeDefinition)> t, SortedSet<string> f, Action<string> s) { types = t; forwards = f; needStruct = s; }
    public static string Base(MetadataReader r, TypeDefinition t) => t.BaseType.IsNil ? "" : t.BaseType.Kind == HandleKind.TypeReference ? r.GetString(r.GetTypeReference((TypeReferenceHandle)t.BaseType).Name) : r.GetString(r.GetTypeDefinition((TypeDefinitionHandle)t.BaseType).Name);
    public static string AttributeName(MetadataReader r, CustomAttribute a)
    {
        if (a.Constructor.Kind == HandleKind.MemberReference) { var p = r.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent; return p.Kind == HandleKind.TypeReference ? r.GetString(r.GetTypeReference((TypeReferenceHandle)p).Name) : ""; }
        return r.GetString(r.GetTypeDefinition(r.GetMethodDefinition((MethodDefinitionHandle)a.Constructor).GetDeclaringType()).Name);
    }
    string Named(string full)
    {
        if (full == "System.Guid") return "GUID"; if (full == "System.Object") return "IInspectable*";
        if (full.EndsWith(".HResult")) return "HRESULT"; if (full.EndsWith(".EventRegistrationToken")) return "INT64";
        if (full.EndsWith(".TimeSpan") || full.EndsWith(".DateTime")) return "INT64";
        if (full.StartsWith("Windows.Foundation.Numerics.") || full.StartsWith("System.Numerics.")) return full[(full.LastIndexOf('.') + 1)..];
        if (!types.TryGetValue(full, out var x)) return "IInspectable*";
        var (r, t) = x; string name = r.GetString(t.Name), b = Base(r, t);
        if (name.Contains((char)96)) return "IInspectable*";
        if (b == "Enum") return "INT32";
        if (b == "ValueType") { needStruct(full); return name; }
        if ((t.Attributes & System.Reflection.TypeAttributes.Interface) != 0 || b == "MulticastDelegate") { forwards.Add(name); return name + "*"; }
        // A class is passed as its default interface.
        foreach (var ih in t.GetInterfaceImplementations())
        {
            var im = r.GetInterfaceImplementation(ih); bool d = im.GetCustomAttributes().Any(a => AttributeName(r, r.GetCustomAttribute(a)) == "DefaultAttribute"); if (!d) continue;
            if (im.Interface.Kind == HandleKind.TypeReference) { var tr = r.GetTypeReference((TypeReferenceHandle)im.Interface); return Named(r.GetString(tr.Namespace) + "." + r.GetString(tr.Name)); }
            if (im.Interface.Kind == HandleKind.TypeDefinition) { var td = r.GetTypeDefinition((TypeDefinitionHandle)im.Interface); return Named(r.GetString(td.Namespace) + "." + r.GetString(td.Name)); }
        }
        return "IInspectable*";
    }
    public string GetPrimitiveType(PrimitiveTypeCode c) => c switch { PrimitiveTypeCode.Void => "void", PrimitiveTypeCode.Boolean => "boolean", PrimitiveTypeCode.Char => "WCHAR", PrimitiveTypeCode.Byte => "BYTE", PrimitiveTypeCode.Int16 => "INT16", PrimitiveTypeCode.UInt16 => "UINT16", PrimitiveTypeCode.Int32 => "INT32", PrimitiveTypeCode.UInt32 => "UINT32", PrimitiveTypeCode.Int64 => "INT64", PrimitiveTypeCode.UInt64 => "UINT64", PrimitiveTypeCode.Single => "FLOAT", PrimitiveTypeCode.Double => "DOUBLE", PrimitiveTypeCode.String => "HSTRING", PrimitiveTypeCode.Object => "IInspectable*", _ => "INT32" };
    public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) { var t = r.GetTypeDefinition(h); return Named(r.GetString(t.Namespace) + "." + r.GetString(t.Name)); }
    public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) { var t = r.GetTypeReference(h); return Named(r.GetString(t.Namespace) + "." + r.GetString(t.Name)); }
    public string GetTypeFromSpecification(MetadataReader r, object g, TypeSpecificationHandle h, byte k) => r.GetTypeSpecification(h).DecodeSignature(this, g);
    public string GetGenericInstantiation(string g, ImmutableArray<string> a) => "IInspectable*";
    public string GetSZArrayType(string e) => e + "[]"; public string GetByReferenceType(string e) => e + "&"; public string GetModifiedType(string m, string u, bool q) => u;
    public string GetArrayType(string e, ArrayShape s) => e + "[]"; public string GetPinnedType(string e) => e; public string GetPointerType(string e) => e + "*"; public string GetFunctionPointerType(MethodSignature<string> s) => "void*";
    public string GetGenericMethodParameter(object g, int i) => "IInspectable*"; public string GetGenericTypeParameter(object g, int i) => "IInspectable*";
}
