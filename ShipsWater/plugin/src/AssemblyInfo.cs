using System.Reflection;

// The compiled DLL's version is single-sourced from Plugin.PluginVersion (the same const the
// [BepInPlugin] attribute uses), so File/Assembly/Product version can never drift from it. The DLL
// now self-reports its real version in Explorer > Properties > Details, in the Workshop bridge's
// copy manifest, and in any DLL-to-DLL comparison - instead of the old 0.0.0.0 that made "which
// version is this file?" impossible to answer. GenerateAssemblyInfo is off in the csproj, so these
// hand-written attributes are the only version attributes and cannot conflict.
//
// AssemblyVersion wants a 4-part major.minor.build.revision, so the const gets a ".0" revision
// appended (a compile-time constant concat); FileVersion and InformationalVersion take the raw
// SemVer string as-is.
[assembly: AssemblyVersion(ShipsWater.Plugin.PluginVersion + ".0")]
[assembly: AssemblyFileVersion(ShipsWater.Plugin.PluginVersion + ".0")]
[assembly: AssemblyInformationalVersion(ShipsWater.Plugin.PluginVersion)]
[assembly: AssemblyTitle(ShipsWater.Plugin.PluginName)]
[assembly: AssemblyProduct(ShipsWater.Plugin.PluginName)]
