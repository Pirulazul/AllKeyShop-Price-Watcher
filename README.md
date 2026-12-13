# AllKeyShop Price Watcher 0.2.0

Complemento GenericPlugin en C# y WPF para Playnite en modo Escritorio. Monitoriza listas públicas de AllKeyShop y avisa cuando un precio observado se acerca al mínimo observado de la serie o del último año.

## Instalar

1. Abre el archivo `.pext` de `dist` con Playnite. También puedes arrastrarlo a la ventana de Playnite en modo Escritorio. Confirma la instalación y reinicia cuando Playnite lo solicite.
2. En **Complementos → Configuración de extensiones → Genéricas → AllKeyShop Price Watcher**, añade la URL de tu lista pública de AllKeyShop.
3. Pulsa **€** en la barra lateral. Selecciona una lista o **Todas las listas**. Usa **Actualizar** para lanzar una comprobación. En la vista global se actualizan las listas activas. Al seleccionar una lista concreta puedes consultarla manualmente aunque esté desactivada.

Cada lista tiene su nombre, URL, activación, intervalo, avisos, margen porcentual, margen alternativo en euros, tipo de vendedor y opción de ignorar juegos en propiedad. Los valores iniciales son 10 %, margen absoluto deshabilitado, 60 minutos, todos los vendedores disponibles e ignorar juegos en propiedad desactivado. Las dos opciones globales, comprobación al inicio y avisos, están activadas. Se puede buscar, mostrar solo ofertas y ordenar pulsando cabeceras. Doble clic en un juego abre su ficha de AllKeyShop.

Desmarca **Activar actualización periódica general** para pausar las listas con intervalo `0`. Las listas con intervalo propio siguen su programación. La comprobación al inicio tiene su propio interruptor y **Actualizar** sigue disponible en el panel. Al volver a activar la actualización periódica general se recupera el intervalo guardado.

Despliega **Columnas del panel** y marca **Mostrar** en las columnas que quieras ver y usa **Subir columna** y **Bajar columna** para ordenarlas. Playnite guarda la disposición para todas las vistas del panel. **Lista** y **Publicado en lista** están ocultas inicialmente y se pueden mostrar desde aquí.

## Qué se compara

Selecciona una fila de la configuración para ajustar sus filtros. Se incluyen regalos y compras directas por defecto. Desmarca **Incluir regalos** para excluir las modalidades Gift. Las ofertas de cuentas y las ofertas sin indicador de cuenta válido se omiten. Por defecto se admiten todas las plataformas, regiones y ediciones. Puedes escribir otra edición según el nombre de la ficha. ROW puede incluir restricciones de activación. Xbox/PC y Steam son plataformas distintas.

- **Tarjeta** muestra el menor importe disponible con comisiones de tarjeta en EUR, según `priceCard` de la ficha. Puede requerir un cupón. El precio definitivo se comprueba en la tienda. **Oferta** indica la plataforma, región, edición y, cuando corresponde, regalo. **Descuento** compara con el precio oficial de tarjeta bajo los mismos filtros de producto.
- **Mejor histórico** toma la menor observación positiva de `history[].min_discount_price` de la serie disponible. **Mejor 1 año** aplica además el límite desde el mismo día del año anterior en UTC, según el final de cada observación. No se utilizan los resúmenes agregados. Si faltan datos en la ventana elegida, no se sustituye por la otra referencia.
- El desplegable **Comparar con** de cada lista determina el mínimo de referencia para avisos, estado, **Solo ofertas**, **Sobre mínimo** y **Fecha referencia**. El valor inicial es **Mejor histórico**. La columna opcional **Comparar con** muestra la selección. Se avisa si el precio actual está dentro del margen porcentual o del margen en euros cuando esté activo.
- Los mínimos incluyen las variantes permitidas por los filtros. Pueden corresponder a otra edición, región o plataforma si se han admitido varias. La serie histórica carece de una marca explícita de cuenta y de un desglose fiable de comisiones. Se descartan las regiones de cuenta identificables. La cobertura puede ser parcial.
- Si falta un precio o el mínimo, el juego sigue visible y se omite su alerta. Un fallo de consulta conserva el último resultado disponible y lo marca como caché. Los avisos se reactivan cuando un precio confirmado sale del margen y vuelve a entrar, o cuando mejora un precio ya avisado. Entre listas, un mismo producto al mismo precio se avisa una sola vez mientras la oferta siga registrada. Si coinciden varios nuevos precios para un producto en una actualización, se muestra el menor candidato.
- Al activar **Ignorar en propiedad** se comparan títulos normalizados de la biblioteca de Playnite, sin distinción de plataforma. Alias y nombres de edición diferentes pueden requerir una coincidencia manual. Los juegos ignorados siguen disponibles en el panel y se pueden ocultar.
- La caché y el estado de avisos se guardan en la carpeta de datos de extensiones de Playnite. Las consultas de precios comparten resultado por ID de catálogo y EUR. Los filtros de vendedor se aplican localmente y cada lista evalúa su propio margen. La actualización automática reutiliza consultas recientes durante 15 minutos. La manual vuelve a consultar y comparte las descargas durante la misma ejecución.
- Se admiten URLs públicas con el formato `https://www.allkeyshop.com/blog/list/usuario/id/`. Los datos se consultan sin sesión. Las listas privadas, ClaveCD y variantes localizadas requieren validación aparte. Si el servicio devuelve HTTP 403 o 429 al pedir precios, el resto de consultas de precios de esa pasada se pospone. También se pausa la pasada tras tres fallos de conexión seguidos. Ante un cambio de HTML, una paginación incompleta conserva la última lista válida.

## Actualizar el complemento

**Buscar actualizaciones** consulta la última versión estable del repositorio oficial. **Detectar** es la opción inicial. Al arrancar Playnite, muestra un aviso si hay una versión superior y permite abrir GitHub. **Detectar e instalar** descarga el paquete al pulsar el aviso, comprueba el SHA-256 publicado por GitHub, el contenido y el manifiesto y abre el instalador normal de Playnite. **No detectar actualizaciones** mantiene disponible la búsqueda manual.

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

La prueba de integración simula Playnite. La verificación con capturas locales usa pares de archivos HTML y JSON con el ID del juego como nombre y el conjunto del 13 de diciembre de 2026. Las capturas no se distribuyen en el repositorio. La prueba en directo consulta la ficha y el histórico de cada producto.

```powershell
dotnet build tests/Smoke.csproj -c Release
.\tests\bin\Release\net462\Smoke.exe --integration
.\tests\bin\Release\net462\Smoke.exe --samples '<carpeta de capturas>'
.\tests\bin\Release\net462\Smoke.exe --live '<URL de tu lista pública>'
```

El contrato de precios se comprobó con las respuestas de AllKeyShop y el proyecto comunitario de referencia. El complemento realiza la consulta directamente desde C#. [allkeyshop-api](https://github.com/sergioalmela/allkeyshop-api) · [Playnite Toolbox](https://api.playnite.link/docs/tutorials/toolbox.html)

## Licencia

[MIT](LICENSE). Las dependencias y referencias se acreditan en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
