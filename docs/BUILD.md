# Build — Windit (Windows Phone 8.1 Silverlight)

## Requisiti

| Componente | Note |
|---|---|
| Windows (x64) | verificato su Windows 11 |
| **Windows Phone 8.1 SDK** | `C:\Program Files (x86)\Microsoft SDKs\Windows Phone\v8.1` + `C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\WindowsPhone\v8.1` |
| MSBuild 14.0 (VS2015) o 12.0 (VS2013) | verificato con `MSBuild 14.0.25420.1` |
| Per deploy/emulatore | Visual Studio 2013/2015 con workload "Silverlight for Windows Phone" |

Il compilatore produce il `.xap` anche da riga di comando senza Visual Studio;
deploy e debug richiedono però VS oppure gli SDK tool (`XapDeployCmd.exe`).

## Comando di build

```powershell
cd src
& "C:\Program Files (x86)\MSBuild\14.0\Bin\MSBuild.exe" Windit.sln `
    /p:Configuration=Release /p:Platform="Any CPU"
```

Output:

- `Windit\Bin\Release\Windit_Release_AnyCPU.xap` — pacchetto telefono
- `Windit.LogReader\bin\Release\Windit.LogReader.exe` — log reader desktop

## Struttura progetto verificata

Il csproj segue la struttura dei progetti WP8.1 Silverlight generati da VS2015:

- `ProjectTypeGuids = {C089C8C0-30E0-4E22-80C0-CE093F111A43};{FAE04EC0-…}`
- `TargetFrameworkIdentifier = WindowsPhone`, `TargetFrameworkVersion = v8.1`,
  `SilverlightApplication = true`, `NoStdLib = true`
- Import in coda:
  1. `Microsoft.WindowsPhone.v8.1.Overrides.targets`
  2. `Microsoft.WindowsPhone.CSharp.targets`
- `Properties\WMAppManifest.xml` come `<None>` + `<SubType>Designer</SubType>`
- `Properties\AppManifest.xml` come `SilverlightManifestTemplate`
- `Package.appxmanifest` come `<AppxManifest>` (richiesto dalla pipeline AppX/Store)

## Problemi noti della WP8.1 SDK (risolti qui)

1. **`MSB4057: _GetRecursiveResolvedSDKReferences` non presente.**
   `Microsoft.Phone.Packaging.targets` (v8.1) elenca questo target in
   `WMAppManifestWinMDRegistrationDependsOn`, ma è definito solo dalla pipeline
   WinRT. Per un progetto Silverlight uno stub vuoto è corretto:
   `<Target Name="_GetRecursiveResolvedSDKReferences" />` dopo gli import.

2. **`APPX1501: il progetto deve avere un elemento AppxManifest`.**
   Serve un `Package.appxmanifest` (schema AppX con `m3:VisualElements`), con le
   immagini Store: `StoreLogo.png` (50×50), `Logo.png` (44×44),
   `SquareTile71x71.png`, `SquareTile150x150.png`, `SplashScreen.png` (480×800).
   Generate da `tools/make_store_assets.py`.

3. **`AppManifest Validation failed. Invalid AppPlatformVersion`.**
   In `Properties\WMAppManifest.xml` gli elementi figli devono stare nel
   **namespace vuoto** (`xmlns=""`), come li salva Visual Studio, anche se la
   root è nel namespace `…/windowsphone/2014/deployment` con
   `AppPlatformVersion="8.1"`.

4. **Namespace XAML dei controlli telefono.**
   `PhoneApplicationPage`, `Pivot`, `LongListSelector`, `WebBrowser`,
   `Panorama` sono in **`Microsoft.Phone.dll`**, namespace
   `Microsoft.Phone.Controls`:
   `xmlns:phone="clr-namespace:Microsoft.Phone.Controls;assembly=Microsoft.Phone"`.
   (L'assembly `Microsoft Phone SDKs\…\Libraries\Microsoft.Phone.Controls.dll`
   è solo un residuo con Pivot/Panorama e non serve.)

5. **API assenti nel profilo Silverlight** (usate alternative):
   `Environment.OSVersion.VersionString` (non disponibile),
   `Application.LoadComponent(Uri)` esiste solo come
   `Application.LoadComponent(object, Uri)` **statico**,
   `WebBrowserTask.URL` è obsoleto → `WebBrowserTask.Uri`,
   `WebUtility`/`ConvertFromUtf32` assenti → `TextUtil` locale.

## Test (nessun SDK richiesto)

I parser condivisi (JSON, markdown, log) si testano con il compiler desktop:

```powershell
$REF = "C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.5"
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /noconfig /langversion:5 /nostdlib+ `
    /out:test\SmokeTest.exe `
    /r:"$REF\mscorlib.dll" /r:"$REF\System.dll" /r:"$REF\System.Core.dll" `
    /r:"$REF\System.Windows.dll" /r:"$REF\PresentationFramework.dll" `
    /r:"$REF\WindowsBase.dll" /r:"$REF\PresentationCore.dll" `
    test\SmokeTest.cs Windit\Json\MiniJson.cs Windit\Util\MarkdownLite.cs `
    Windit\Util\Converters.cs Windit.LogReader\LogRecord.cs `
    Windit.LogReader\LogParser.cs
test\SmokeTest.exe
```

## Deploy

- **Emulatore**: Visual Studio → F5, oppure
  `XapDeployCmd.exe /targettype:xd /launchdebug:true …\Windit_Debug_AnyCPU.xap`
- **Device**: `XapDeployCmd.exe /targetdevice:…` con il telefono in modalità
  sviluppatore (registrazione via Windows Phone Developer Registration tool).
- **Store/interop**: il `.xap` risultante è un pacchetto Silverlight 8.1
  standard (`AppManifest.xaml` + `WMAppManifest.xml` + `MDILProjectFiles.xml`).

## Estrazione asset (riproducibile)

```powershell
python tools\extract_assets.py      # colors.xml/dimens.xml/font/vector -> XAML + PNG
python tools\make_appbar_icons.py   # 12 icone ApplicationBar 62x62 (bianche)
python tools\make_store_assets.py   # asset Store per Package.appxmanifest
python tools\verify_paths.py        # verifica pixel-perfect delle geometrie
```

Sorgente: `re_workspace/decoded/base_apktool/res` (APK decompilato con
apktool 2.9.3). Report completo: `assets/EXTRACTION_REPORT.md`.