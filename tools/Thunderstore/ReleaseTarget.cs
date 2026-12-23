// The game executable selects the native Doorstop loader. The five .NET 3.5
// mod assemblies are the same on all platforms, including both Linux ABIs.
internal sealed record Loader(string Platform, string Hash, string Library, string Description)
{
    internal string Archive => $"BepInEx_{Platform}_{PackageSet.LoaderVersion}.zip";
    internal string Url => $"https://github.com/BepInEx/BepInEx/releases/download/v{PackageSet.LoaderVersion}/{Archive}";
    internal string PackageId => $"DuskersLoader-{PackageSet.LoaderVersion}-{Platform.Replace('_', '-')}";

    internal static readonly Loader Windows = new("win_x86",
        "A4024DAFACA5D3784097E34B3C2921415030C0B461E52F30053ED8914BE9622D", "winhttp.dll",
        "32-bit Windows Duskers, including Proton");
    internal static readonly Loader Linux64 = new("linux_x64",
        "F8AC87A97FB1EF85451C04ACE1FDDB7DD7EB0B079C179B989D6BC462C98BD365", "libdoorstop.so",
        "native Linux Duskers with an .x86_64 executable");
    internal static readonly Loader Linux32 = new("linux_x86",
        "EB13B4E9D5422542E586F91F63CBD6CDE3A223D5A581B3DEC2C40EFC4153DFE7", "libdoorstop.so",
        "native Linux Duskers with an .x86 executable");
    internal static readonly Loader Mac = new("macos_universal",
        "2E711E21F6570DA964FCE4654B1976500DBE043F61778BCE0008500078564638", "libdoorstop.dylib",
        "the macOS Duskers app");
}

internal sealed record ReleaseTarget(string Name, string Guide, params Loader[] Loaders)
{
    internal static readonly ReleaseTarget Windows = new("Windows-x86", "INSTALL.md", Loader.Windows);
    internal static readonly ReleaseTarget Linux = new("Linux", "docs/install-linux.md", Loader.Linux64, Loader.Linux32);
    internal static readonly ReleaseTarget Mac = new("macOS", "docs/install-macos.md", Loader.Mac);
    internal static readonly ReleaseTarget Proton = new("Proton-SteamDeck", "docs/install-proton.md", Loader.Windows);
    internal static readonly ReleaseTarget[] All = { Windows, Linux, Mac, Proton };
}
