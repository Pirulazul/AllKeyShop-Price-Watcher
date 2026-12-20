# Preparación para el catálogo de Playnite

La [base oficial de complementos](https://github.com/JosefNemec/PlayniteAddonDatabase#readme) mantiene las altas en pausa y prevé reanudarlas mediante un nuevo portal. Esta carpeta contiene una propuesta en el formato documentado actualmente. Antes de enviarla, revisa el procedimiento vigente. Para excepciones, el equipo de Playnite indica que los colaboradores veteranos de confianza pueden contactar con Crow en su Discord.

## Archivos

- [Ficha en inglés](addons/generic/Pirulazul_AllKeyShopPriceWatcher.yaml) para la categoría `Generic`. En el formato actual corresponde a `addons/generic/Pirulazul_AllKeyShopPriceWatcher.yaml` en la base oficial.
- [Manifiesto de instalación](../installer.yaml) para la raíz de la rama `main` de este proyecto. La ficha usa su [URL pública estable](https://raw.githubusercontent.com/Pirulazul/AllKeyShop-Price-Watcher/main/installer.yaml).
- [Icono](../icon.png) y [código fuente](https://github.com/Pirulazul/AllKeyShop-Price-Watcher). La ficha usa el mismo identificador, nombre y autor que [extension.yaml](../extension.yaml).

## Comprobaciones antes del envío

1. Publica `installer.yaml` en la raíz de `main` del repositorio del complemento. La ficha debe poder descargarlo sin autenticación. Los dos manifiestos quedan fuera del paquete instalable.
2. Desde la raíz del proyecto, ejecuta las comprobaciones con acceso a Internet. Para instalaciones portátiles, ajusta la ruta a Toolbox.

```powershell
$toolbox = Join-Path $env:LOCALAPPDATA 'Playnite\Toolbox.exe'
& $toolbox verify Installer (Resolve-Path .\installer.yaml).Path
if ($LASTEXITCODE -ne 0) { throw 'Revisa el instalador y el enlace del paquete.' }
& $toolbox verify Addon (Resolve-Path .\catalog\addons\generic\Pirulazul_AllKeyShopPriceWatcher.yaml).Path
if ($LASTEXITCODE -ne 0) { throw 'Revisa la ficha y el acceso público a los recursos.' }
```

3. Comprueba en un perfil de prueba que la instalación conserva el identificador, el icono y las preferencias. Comprueba también el panel de escritorio. Las consultas de precios acceden a AllKeyShop.
4. Cuando se admitan nuevas altas, adapta la ficha al canal indicado por Playnite. Si sigue vigente el procedimiento por pull request, envía únicamente la ficha a la base oficial. El manifiesto de instalación se mantiene aquí.

## Información para la revisión

**AllKeyShop Price Watcher** is an unofficial generic plugin for Playnite Desktop. It reads public AllKeyShop wishlist pages and price histories in EUR. No AllKeyShop credentials are needed. Library title matching and price comparisons run locally. Users can change request pacing, pause behavior and refresh intervals. The source and MIT license are public.

The plugin checks GitHub Releases for updates by default. Users can disable this check. Package download requires the install option and a user action. The plugin checks the GitHub asset digest and package contents before opening the Playnite installer. See [PluginUpdates.cs](../PluginUpdates.cs), [AllKeyShopClient.cs](../AllKeyShopClient.cs) and [Pack.ps1](../Pack.ps1).

## Futuras versiones

Después de publicar cada versión estable, añade una entrada al principio de `Packages` con su versión, versión mínima del SDK, fecha de publicación UTC, enlace directo al archivo `.pext` y cambios. Conserva las entradas anteriores para clientes compatibles. Vuelve a validar ambos manifiestos. Si Playnite gestiona las actualizaciones desde el catálogo, revisa la detección propia de GitHub para evitar avisos duplicados.
