using System.Reflection;

// The compiled DLL's version is single-sourced from Plugin.PluginVersion (the same const the
// [BepInPlugin] attribute uses), so File/Assembly/Product version can never drift from it.
// GenerateAssemblyInfo is off in the csproj, so these hand-written attributes are the only version
// attributes and cannot conflict.
//
// AssemblyVersion wants a 4-part major.minor.build.revision, so the const gets a ".0" revision
// appended (a compile-time constant concat); FileVersion and InformationalVersion take the raw
// SemVer string as-is.
[assembly: AssemblyVersion(TestudoSafePump.Plugin.PluginVersion + ".0")]
[assembly: AssemblyFileVersion(TestudoSafePump.Plugin.PluginVersion + ".0")]
[assembly: AssemblyInformationalVersion(TestudoSafePump.Plugin.PluginVersion)]
[assembly: AssemblyTitle(TestudoSafePump.Plugin.PluginName)]
[assembly: AssemblyProduct(TestudoSafePump.Plugin.PluginName)]
