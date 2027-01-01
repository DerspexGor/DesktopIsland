# Сборка и релиз

## Файлы
- `DesktopIsland.csproj`, `DesktopIsland.slnx` (плагины в slnx не входят)
- `Package.appxmanifest`, `app.manifest`, `Properties/launchSettings.json`
- `build-plugin.ps1`, `installer/build.ps1`, `installer/setup.iss`
- `README.md`, `LICENSE`
- `.editorconfig`, `.gitattributes`, `.gitignore`
- `Assets/AppIcon.ico`, `Assets/SplashScreen.scale-200.png`, `Assets/StoreLogo.png`, `Assets/Wide310x150Logo.scale-200.png`
- `Assets/Square150x150Logo.scale-200.png`, `Assets/Square44x44Logo.scale-200.png`
- `Assets/Square44x44Logo.targetsize-24_altform-unplated.png`, `Assets/Square44x44Logo.targetsize-48_altform-lightunplated.png`

## Порядок сборки установщика (из корня)
`.\installer\build.ps1` сам собирает Music и Docker в `artifacts\official`, затем publish и Inno Setup 7.

## Инварианты
- Версия приложения в трёх местах: `DesktopIsland.csproj`, `Package.appxmanifest`, `setup.iss` (`AppVersion`, имя файла).
- `Microsoft.WindowsAppSDK` одной версии во всех csproj.
- Два режима: unpackaged (установщик) и MSIX.

## Известные проблемы
- `build-plugin.ps1` удаляет все `.xaml`, включая нужный HelloExtension `View.xaml`.
- `README.md` ссылается на `DesktopIsland-Setup-0.1.0.exe`.

## Также проверить
`PluginStore` (раскладка bundled), `AppPaths` и `StartupService` (очистка при удалении).
