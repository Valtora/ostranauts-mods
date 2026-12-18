// RefCheck: resolves every reference a built mod DLL makes into Assembly-CSharp against an
// installed game build, so a game update's binary breaks show up before players hit them as
// MissingMethodException / MissingFieldException. See docs/game-updates.md.
//
//   dotnet run -c Release --project tools\RefCheck                       every mod in the workspace
//   dotnet run -c Release --project tools\RefCheck -- <a.dll> <b.dll>     specific DLLs
//   dotnet run -c Release --project tools\RefCheck -- --game <dir> ...    another game install
//
// With no DLLs given it checks BepInEx\plugins\<Mod>\<Mod>.dll, the live-deployed copy, for every
// sibling of ModTools that carries a deploy.ps1 shim. Exit code 1 if anything failed to resolve.
//
// Output, per DLL:
//   MISSING TYPE / MISSING MEMBER   a compiled reference the game no longer has. Breaks at JIT.
//   PATCH                           each [HarmonyPatch] attribute target, resolved the way
//                                   AccessTools.Method does (first class in the hierarchy that
//                                   declares the name), and each injected parameter name.
//   REFLECT                         a string literal passed to AccessTools / Type / Traverse member
//                                   lookups, and what it names on the game type when the type is
//                                   known at compile time. Reflection fails at runtime, not at JIT,
//                                   so a NOT FOUND here is only a break if the code has no fallback.
//                                   Read each one against the source.
using Mono.Cecil;
using Mono.Cecil.Cil;

string game = @"C:\Program Files (x86)\Steam\steamapps\common\Ostranauts";
var dlls = new List<string>();
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--game" && i + 1 < args.Length) game = args[++i];
    else dlls.Add(args[i]);
}

string managed = Path.Combine(game, "Ostranauts_Data", "Managed");
string gameDll = Path.Combine(managed, "Assembly-CSharp.dll");
if (!File.Exists(gameDll))
{
    Console.Error.WriteLine("No Assembly-CSharp.dll under " + managed + ". Pass --game <install dir>.");
    return 2;
}

if (dlls.Count == 0)
{
    string workspace = FindWorkspaceRoot();
    if (workspace == null)
    {
        Console.Error.WriteLine("Could not locate the workspace root from " + AppContext.BaseDirectory + ". Pass DLL paths.");
        return 2;
    }
    foreach (string repo in Directory.GetDirectories(workspace).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
    {
        string name = Path.GetFileName(repo);
        if (name == "ModTools" || !File.Exists(Path.Combine(repo, "deploy.ps1"))) continue;
        string deployed = Path.Combine(game, "BepInEx", "plugins", name, name + ".dll");
        if (File.Exists(deployed)) dlls.Add(deployed);
        else Console.WriteLine($"(skipped {name}: no deployed {deployed})");
    }
}

var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(managed);
resolver.AddSearchDirectory(Path.Combine(game, "BepInEx", "core"));
var readerParams = new ReaderParameters { AssemblyResolver = resolver };
ModuleDefinition gameModule = AssemblyDefinition.ReadAssembly(gameDll, readerParams).MainModule;
Console.WriteLine("Game: " + gameDll + " (" + File.GetLastWriteTime(gameDll).ToString("yyyy-MM-dd HH:mm") + ")");

var reflectNames = new HashSet<string> { "Field", "Method", "Property", "GetField", "GetMethod", "GetProperty",
    "FieldRefAccess", "StaticFieldRefAccess", "DeclaredMethod", "DeclaredField", "DeclaredProperty", "PropertyGetter",
    "PropertySetter", "MethodDelegate", "TypeByName", "GetNestedType", "FirstMethod", "DeclaredPropertyGetter",
    "DeclaredPropertySetter" };
var injectedSpecial = new HashSet<string> { "__instance", "__result", "__state", "__args", "__originalMethod",
    "__runOriginal", "__exception" };

int failures = 0;
foreach (string path in dlls)
{
    ModuleDefinition mod = AssemblyDefinition.ReadAssembly(path, readerParams).MainModule;
    Console.WriteLine();
    Console.WriteLine($"===== {path}  ({File.GetLastWriteTime(path):yyyy-MM-dd HH:mm})");

    int typeRefs = 0, memberRefs = 0, unresolved = 0;
    foreach (TypeReference tr in mod.GetTypeReferences())
    {
        if (!IsGame(tr.Scope)) continue;
        typeRefs++;
        if (TryResolve(tr) == null) { unresolved++; Console.WriteLine("  MISSING TYPE   " + tr.FullName); }
    }
    foreach (MemberReference mr in mod.GetMemberReferences())
    {
        TypeReference dt = mr.DeclaringType;
        IMetadataScope scope = dt is GenericInstanceType git ? git.ElementType.Scope : dt?.Scope;
        if (!IsGame(scope)) continue;
        memberRefs++;
        IMemberDefinition def = null;
        try { def = mr is FieldReference fr ? fr.Resolve() : mr is MethodReference m ? m.Resolve() : null; } catch { }
        if (def == null) { unresolved++; Console.WriteLine("  MISSING MEMBER " + mr.FullName); }
    }
    Console.WriteLine($"  {typeRefs} type refs, {memberRefs} member refs into Assembly-CSharp, {unresolved} unresolved");
    failures += unresolved;

    foreach (TypeDefinition t in mod.GetTypes())
    {
        failures += CheckHarmonyPatch(t);
    }
    foreach (TypeDefinition t in mod.GetTypes())
    foreach (MethodDefinition m in t.Methods.Where(x => x.HasBody))
    {
        ReportReflection(t, m);
    }
}

Console.WriteLine();
Console.WriteLine(failures == 0 ? "No unresolved references or patch targets." : failures + " unresolved reference(s) or patch target(s).");
return failures == 0 ? 0 : 1;

bool IsGame(IMetadataScope s) => s != null && (s.Name == "Assembly-CSharp" || s.Name == "Assembly-CSharp.dll");

TypeDefinition TryResolve(TypeReference tr)
{
    try { return tr?.Resolve(); } catch { return null; }
}

IEnumerable<TypeDefinition> Hierarchy(TypeDefinition t)
{
    while (t != null)
    {
        yield return t;
        t = TryResolve(t.BaseType);
    }
}

string Sig(MethodDefinition m) =>
    m.ReturnType.Name + " (" + string.Join(", ", m.Parameters.Select(p => p.ParameterType.Name + " " + p.Name)) + ")";

string Describe(TypeDefinition t, string name)
{
    foreach (TypeDefinition h in Hierarchy(t))
    {
        var kinds = new List<string>();
        FieldDefinition f = h.Fields.FirstOrDefault(x => x.Name == name);
        if (f != null) kinds.Add("field " + f.FieldType.Name + (f.IsPublic ? "" : " (nonpublic)"));
        if (h.Properties.Any(p => p.Name == name)) kinds.Add("property");
        List<MethodDefinition> ms = h.Methods.Where(m => m.Name == name).ToList();
        if (ms.Count > 0) kinds.Add($"method x{ms.Count}: " + string.Join(" | ", ms.Select(Sig)));
        if (h.NestedTypes.Any(n => n.Name == name)) kinds.Add("nested type");
        if (kinds.Count > 0) return h.Name + ": " + string.Join("; ", kinds);
    }
    return null;
}

// A [HarmonyPatch(typeof(X), "Name"[, argTypes][, MethodType])] class: resolve the target and the
// parameter names its Prefix/Postfix/Finalizer inject. Returns the number of failures.
int CheckHarmonyPatch(TypeDefinition t)
{
    List<CustomAttribute> attrs = t.CustomAttributes.Where(a => a.AttributeType.Name == "HarmonyPatch").ToList();
    if (attrs.Count == 0) return 0;
    TypeReference targetType = null; string targetName = null; TypeReference[] argTypes = null; string methodType = null;
    foreach (CustomAttribute a in attrs)
    foreach (CustomAttributeArgument ca in a.ConstructorArguments)
    {
        if (ca.Value is TypeReference trr) targetType = trr;
        else if (ca.Value is string s) targetName = s;
        else if (ca.Value is CustomAttributeArgument[] arr) argTypes = arr.Select(x => (TypeReference)x.Value).ToArray();
        else if (ca.Type.Name == "MethodType") methodType = ca.Value.ToString();
    }
    if (targetType == null)
    {
        Console.WriteLine($"  PATCH {t.Name}: no target on the attribute (TargetMethod(s) chooses at runtime; check by hand)");
        return 0;
    }
    TypeDefinition ttd = TryResolve(targetType);
    if (ttd == null) { Console.WriteLine($"  PATCH {t.Name}: target type {targetType.FullName} MISSING"); return 1; }

    MethodDefinition target = null; string note;
    if (methodType == "1" || methodType == "2")
    {
        PropertyDefinition prop = Hierarchy(ttd).SelectMany(h => h.Properties).FirstOrDefault(p => p.Name == targetName);
        target = methodType == "1" ? prop?.GetMethod : prop?.SetMethod;
        note = target == null ? "MISSING property accessor" : "ok (property)";
    }
    else
    {
        TypeDefinition owner = Hierarchy(ttd).FirstOrDefault(h => h.Methods.Any(m => m.Name == targetName));
        List<MethodDefinition> cands = owner?.Methods.Where(m => m.Name == targetName).ToList() ?? new List<MethodDefinition>();
        if (argTypes != null)
            cands = cands.Where(m => m.Parameters.Count == argTypes.Length
                && m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(argTypes.Select(x => x.FullName))).ToList();
        target = cands.Count == 1 ? cands[0] : null;
        note = cands.Count == 0 ? "MISSING" : cands.Count > 1 ? $"AMBIGUOUS x{cands.Count}" : $"ok ({owner.Name}.{target.Name}: {Sig(target)})";
    }
    Console.WriteLine($"  PATCH {t.Name} -> {ttd.Name}.{targetName}: {note}");
    if (target == null) return 1;

    int bad = 0;
    foreach (MethodDefinition pm in t.Methods.Where(m => m.Name is "Prefix" or "Postfix" or "Finalizer"))
    foreach (ParameterDefinition p in pm.Parameters)
    {
        string n = p.Name;
        if (injectedSpecial.Contains(n)) continue;
        if (n.StartsWith("___"))
        {
            string field = n.Substring(3);
            if (!Hierarchy(ttd).Any(h => h.Fields.Any(f => f.Name == field)))
            {
                Console.WriteLine($"    {pm.Name} injects field {field}: MISSING");
                bad++;
            }
            continue;
        }
        if (n.StartsWith("__")) continue;
        ParameterDefinition tp = target.Parameters.FirstOrDefault(x => x.Name == n);
        if (tp == null)
        {
            Console.WriteLine($"    {pm.Name} parameter '{n}': no such parameter on the target");
            bad++;
        }
        else if (tp.ParameterType.FullName.TrimEnd('&') != p.ParameterType.FullName.TrimEnd('&'))
        {
            Console.WriteLine($"    {pm.Name} parameter '{n}': {p.ParameterType.FullName} vs target {tp.ParameterType.FullName}");
            bad++;
        }
    }
    return bad;
}

// Each call into a reflection lookup, paired with the string literal nearest before it.
void ReportReflection(TypeDefinition t, MethodDefinition m)
{
    Mono.Collections.Generic.Collection<Instruction> ins = m.Body.Instructions;
    for (int j = 0; j < ins.Count; j++)
    {
        if (!(ins[j].OpCode == OpCodes.Call || ins[j].OpCode == OpCodes.Callvirt) || !(ins[j].Operand is MethodReference call))
            continue;
        string dn = call.DeclaringType.Name;
        if (!((dn == "AccessTools" || dn == "Type" || dn.StartsWith("Traverse")) && reflectNames.Contains(call.Name)))
            continue;

        // Wide enough for GetMethod(name, flags, null, new[] { typeof(A), typeof(B) }, null), whose
        // type array puts about 17 instructions between the name and the call.
        int k = j - 1;
        while (k >= 0 && j - k <= 24 && ins[k].OpCode != OpCodes.Ldstr) k--;
        if (k < 0 || ins[k].OpCode != OpCodes.Ldstr) continue;
        string name = (string)ins[k].Operand;

        TypeReference owner = call is GenericInstanceMethod gim && gim.GenericArguments.Count > 0 ? gim.GenericArguments[0] : null;
        for (int b = k - 1; b >= Math.Max(0, k - 6) && owner == null; b--)
            if (ins[b].OpCode == OpCodes.Ldtoken && ins[b].Operand is TypeReference lt) owner = lt;

        TypeDefinition otd = owner != null && IsGame(owner.Scope) ? TryResolve(owner) : null;
        string res = otd == null ? "(type not known at compile time; check by hand)" : (Describe(otd, name) ?? "NOT FOUND");
        Console.WriteLine($"  REFLECT {t.Name}.{m.Name}: {dn}.{call.Name}(\"{name}\") on {owner?.Name ?? "?"} -> {res}");
    }
}

// ModTools is the directory holding deploy.ps1 above the running binary; its parent is the workspace.
string FindWorkspaceRoot()
{
    for (DirectoryInfo d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
    {
        if (File.Exists(Path.Combine(d.FullName, "deploy.ps1")) && Directory.Exists(Path.Combine(d.FullName, "docs")))
            return d.Parent?.FullName;
    }
    return null;
}
