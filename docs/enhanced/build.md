# Reproducible build

Use the exact source bundle or the Git milestones distributed with the release. The verified SDK on Linux was .NET **10.0.405**. Install .NET 10 for Windows build and validation. The WinUI build follows upstream's Windows build environment and NuGet package versions. Use Visual Studio 2026 or its Build Tools with Windows app development support if the Windows CLI build requires MSBuild.

## Companion

From the repository root, run the focused tests and publish.

~~~powershell
dotnet test RHI.Enhanced.Tests/RHI.Enhanced.Tests.csproj -c Release
dotnet publish RHI.Enhanced.Tool/RHI.Enhanced.Tool.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o artifacts/enhanced/companion-win-x64
~~~

There are no runtime redistributables to install for the companion itself. ReShade, your GPU driver and vendor support are separate game requirements. The build downloads only .NET and project NuGet dependencies. The companion verifies the separately fetched AeonSR asset at install time.

## WinUI fork

Run on Windows from the repository root.

~~~powershell
python tools/i18n.py check
dotnet build RenoDXCommander/RenoDXCommander.csproj -p:Platform=x64
dotnet build RHI.Cli/RHI.Cli.csproj -p:Platform=x64
dotnet test RenoDXCommander.Tests/RenoDXCommander.Tests.csproj -p:Platform=x64
dotnet test RHI.Enhanced.Tests/RHI.Enhanced.Tests.csproj -c Release
.\tools\build-enhanced.ps1 -Target Both
~~~

The script publishes the desktop app with the standard RHI settings and helpers into **artifacts/enhanced/desktop-win-x64**. It creates **portable.mode** to keep experimental data beside that copy. Launch **RHI.exe** there after the publish. The desktop package carries its .NET runtime, and its command-line and DropHelper tools are self-contained. Use a Windows account that can write to your RHI folder and the relevant game directory.

The script publishes the self-contained terminal companion to **artifacts/enhanced/companion-win-x64**. To reproduce the companion ZIP, put the release EXE, the repository GPL license, the .NET SDK LICENSE and ThirdPartyNotices files, and these usage docs into a ZIP. The release checksums verify the supplied bytes. Archive timestamps, paths and tooling can affect byte-for-byte reproduction.

## Git milestones

To use the incremental Git bundle, clone upstream and fetch both branch refs.

~~~powershell
git clone https://github.com/RankFTW/RHI.git
cd RHI
git fetch C:\Downloads\rhi-enhanced-milestones.bundle "refs/heads/enhanced/*:refs/heads/enhanced/*"
git switch enhanced/intelligent-frame-management
~~~

The source ZIP can be used without Git. The reconstruction branch contains the first module. The frame-management branch includes reconstruction plus the second module, the companion and release documentation. [Upstream baseline](https://github.com/RankFTW/RHI/tree/011c6b68be6a68450efef82b5080c47a230ec5a9)
