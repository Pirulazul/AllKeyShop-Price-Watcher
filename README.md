# AllKeyShop Price Watcher 0.1.3

Complemento GenericPlugin en C# y WPF para Playnite en modo Escritorio. Monitoriza listas públicas de AllKeyShop y avisa cuando un precio observado se acerca al mínimo histórico publicado.

## Instalar

1. Abre el archivo `.pext` de `dist` con Playnite. También puedes arrastrarlo a la ventana de Playnite en modo Escritorio. Confirma la instalación y reinicia cuando Playnite lo solicite.
2. En **Complementos → Configuración de extensiones → Genéricas → AllKeyShop Price Watcher**, añade la URL de tu lista pública de AllKeyShop.
3. Pulsa **€** en la barra lateral. Selecciona una lista o **Todas las listas**. Usa **Actualizar** para lanzar una comprobación. En la vista global se actualizan las listas activas. Al seleccionar una lista concreta puedes consultarla manualmente aunque esté desactivada.

Cada lista tiene su nombre, URL, activación, intervalo, avisos, margen porcentual, margen alternativo en euros, tipo de vendedor y opción de ignorar juegos en propiedad. Los valores iniciales son 10 %, margen absoluto deshabilitado, 60 minutos, todos los vendedores disponibles e ignorar juegos en propiedad desactivado. Las dos opciones globales, comprobación al inicio y avisos, están activadas. Se puede buscar, mostrar solo ofertas y ordenar pulsando cabeceras. Doble clic en un juego abre su ficha de AllKeyShop.

Desmarca **Activar actualización periódica general** para pausar las listas con intervalo `0`. Las listas con intervalo propio siguen su programación. La comprobación al inicio tiene su propio interruptor y **Actualizar** sigue disponible en el panel. Al volver a activar la actualización periódica general se recupera el intervalo guardado.

En **Columnas del panel**, marca **Mostrar** en las columnas que quieras ver y usa **Subir columna** y **Bajar columna** para ordenarlas. Playnite guarda la disposición para todas las vistas del panel. **Lista** y **Publicado en lista** están ocultas inicialmente y se pueden mostrar desde aquí.

## Qué se compara

- El **precio en descuento** es el menor importe con descuento registrado en la observación más reciente de cada combinación de tienda, edición y región que admite la lista, con antigüedad máxima de siete días en el momento de la consulta. El **precio oficial** es el menor importe reciente de una tienda oficial. **Descuento** muestra el porcentaje ahorrado, calculado como `(precio oficial − precio en descuento) ÷ precio oficial`. Por ejemplo, bajar de 50 € a 30 € supone un ahorro del 40 %. Si falta alguno de los precios o el oficial es cero, aparece un guion.
- El **mínimo histórico** procede de los resúmenes de AllKeyShop en EUR por producto y tipo de vendedor. **Todos** toma el menor valor disponible de ambas categorías. El criterio de alerta es `actual ≤ mínimo × (1 + margen / 100)` o, si se configuró el margen absoluto, `actual ≤ mínimo + margen en euros`.
- El alcance histórico agrega regiones y ediciones. La plataforma de catálogo corresponde a la ficha guardada en la lista. Esta versión ofrece los filtros de vendedor **Todos**, **Oficiales** y **Revendedores**. La clasificación de revendedores procede de los vendedores fuera del conjunto oficial de AllKeyShop y carece de una distinción fiable entre claves y cuentas. Los mínimos tampoco garantizan región, DRM, edición, activación o gastos finales de compra. Verifica esos detalles en la ficha antes de comprar.
- Si falta un precio o el mínimo, el juego sigue visible y se omite su alerta. Un fallo de consulta conserva el último resultado disponible y lo marca como caché. Los avisos se reactivan cuando un precio confirmado sale del margen y vuelve a entrar, o cuando mejora un precio ya avisado. Entre listas, un mismo producto al mismo precio se avisa una sola vez mientras la oferta siga registrada. Si coinciden varios nuevos precios para un producto en una actualización, se muestra el menor candidato.
- Al activar **Ignorar en propiedad** se comparan títulos normalizados de la biblioteca de Playnite, sin distinción de plataforma. Alias y nombres de edición diferentes pueden requerir una coincidencia manual. Los juegos ignorados siguen disponibles en el panel y se pueden ocultar.
- La caché y el estado de avisos se guardan en la carpeta de datos de extensiones de Playnite. Las consultas de precios comparten resultado por ID de catálogo y EUR. Los filtros de vendedor se aplican localmente y cada lista evalúa su propio margen. La actualización automática reutiliza consultas recientes durante 15 minutos. La manual vuelve a consultar y comparte las descargas durante la misma ejecución.
- Se admiten URLs públicas con el formato `https://www.allkeyshop.com/blog/list/usuario/id/`. Los datos se consultan sin sesión. Las listas privadas, ClaveCD y variantes localizadas requieren validación aparte. Si el servicio devuelve HTTP 403 o 429 al pedir precios, el resto de consultas de precios de esa pasada se pospone. Ante un cambio de HTML, una paginación incompleta conserva la última lista válida.

## Compilar y empaquetar

Windows, SDK de .NET con soporte WPF, referencias de .NET Framework 4.6.2 y Playnite con SDK 6.13 o posterior de la serie 6 y las bibliotecas de su distribución. La compilación utiliza los paquetes de NuGet PlayniteSDK 6.13.0, AngleSharp 0.9.9 y Newtonsoft.Json 10.0.3. El complemento utiliza los ensamblados que ya distribuye Playnite.

```powershell
dotnet build AllKeyShopPriceWatcher.csproj -c Release
.\Pack.ps1
# Para una instalación portátil
.\Pack.ps1 -Toolbox 'C:\Playnite\Toolbox.exe'
```

El script genera `dist/AllKeyShopWatcher_<versión>.pext` con la versión de `extension.yaml`.

## Verificación

Prueba real desde el cliente C# el 10 de diciembre de 2026 con la lista de ejemplo. Se leyeron **52 juegos** en dos páginas de **50 + 2**, todos con ID de catálogo. AllKeyShop publicó precio directamente en la lista para 44, el histórico devolvió observaciones recientes para 43 y un mínimo para 44. Ocho respuestas carecían de datos. La pasada final completó las 52 consultas sin errores.

Para *Wolfenstein The New Order*, la ficha de producto con ID 698 devolvió mínimos de **3,99 €** en tiendas oficiales y **0,14 €** en revendedores. El identificador de fila de la lista era distinto del ID de catálogo. La comprobación de paginación rechazó intencionadamente una página truncada. Las pruebas de integración con un host simulado comprobaron caché compartida, márgenes independientes, exclusión opcional, avisos al bajar y volver al margen, persistencia tras reiniciar y recuperación de errores HTTP.

Toolbox generó el paquete con el manifiesto y la DLL. Se extrajo la DLL del paquete, se cargó con el SDK 6.20 de la instalación local y se crearon sus controles de ajustes y barra lateral en un host de prueba. La instalación y la interacción visual dentro de una sesión real de Playnite quedan por verificar.

```powershell
dotnet build tests/Smoke.csproj -c Release
.\tests\bin\Release\net462\Smoke.exe --integration
.\tests\bin\Release\net462\Smoke.exe --live '<URL de tu lista pública>'
```

El contrato de precios se comprobó con las respuestas de AllKeyShop y el proyecto comunitario de referencia. El complemento realiza la consulta directamente desde C#. [allkeyshop-api](https://github.com/sergioalmela/allkeyshop-api) · [Playnite Toolbox](https://api.playnite.link/docs/tutorials/toolbox.html)

## Licencia

[MIT](LICENSE). Las dependencias y referencias se acreditan en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

