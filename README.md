# AllKeyShop Price Watcher 0.2.6

Complemento para Playnite en modo Escritorio. Compara los precios publicados en listas públicas de AllKeyShop con el mínimo de los últimos 12 meses.

## Instalar

**Si usas la 0.2.0 o la 0.2.1, abre manualmente el paquete de la versión actual.** El verificador de esas versiones solo acepta archivos en la raíz y rechaza la carpeta `Localization`. Desde la 0.2.2, el actualizador admite también los diccionarios de idioma.

1. Abre el archivo `.pext` de `dist` con Playnite. También puedes arrastrarlo a la ventana de Playnite en modo Escritorio. Confirma la instalación y reinicia cuando Playnite lo solicite.
2. En **Complementos → Configuración de extensiones → Genéricas → AllKeyShop Price Watcher**, añade la URL de tu lista pública de AllKeyShop.
3. Pulsa **€** en la barra lateral. Selecciona una lista o **Todas las listas**. Usa **Actualizar** para lanzar una comprobación. En la vista global se actualizan las listas activas. Al seleccionar una lista concreta puedes consultarla manualmente aunque esté desactivada.

Cada lista conserva su nombre, URL, activación, intervalo, avisos, márgenes e interruptor para ignorar juegos en propiedad. El margen inicial es del 10 %, el umbral en euros está desactivado y se incluyen juegos en propiedad. Puedes buscar, mostrar solo ofertas y ordenar pulsando las cabeceras. Un doble clic abre la ficha en el navegador.

Desmarca **Activar actualización periódica general** para pausar las listas con intervalo `0`. Las listas con intervalo propio siguen su programación. La comprobación al inicio tiene su propio interruptor y **Actualizar** sigue disponible en el panel. Al volver a activar la actualización periódica general se recupera el intervalo guardado.

En **Columnas del panel** puedes elegir las columnas visibles y su orden. Se conserva el orden relativo y la visibilidad de las columnas anteriores. Si el nombre del juego va primero, se mantiene fijo al desplazarse horizontalmente.

## Qué se compara

- **Precio actual**, **Precio oficial**, **Tienda oficial**, **Descuento %** y **Metacritic** proceden de cada fila de la lista. La tienda corresponde al precio oficial. No se descargan portadas ni fichas. Un guion indica que falta el dato.
- **Ahorro €** resta el precio actual al oficial. **Diferencia €** resta el mínimo anual al precio actual. **Sobre mínimo %** expresa esa diferencia respecto al mínimo anual.
- **Mejor 1 año** combina el histórico consultado con el menor precio publicado observado cada día UTC. Una bajada actualiza el mínimo y su fecha en la misma lectura de la lista, sin adelantar el turno de consulta. Si después sube el precio o el servicio devuelve una cifra mayor, el mínimo local se conserva hasta que salga de los últimos 12 meses.
- **Fecha del mínimo** corresponde a la observación del precio. **Última actualización** indica cuándo se leyó la lista. La consulta del histórico tiene su propia fecha para ordenar la cola.
- La comparación agrupa tiendas, regiones, plataformas y ediciones. El histórico descarta las regiones identificadas como cuentas. El precio publicado no permite comprobar el tipo de oferta, la variante ni las comisiones. Comprueba las condiciones antes de comprar.
- Se avisa si el importe entra en el margen porcentual o en el umbral en euros de la lista. Si falta un precio o un mínimo, se conserva la fila sin generar avisos.
- Al activar **Ignorar en propiedad** se comparan títulos normalizados de la biblioteca de Playnite, sin distinción de plataforma. Alias y nombres de edición diferentes pueden requerir una coincidencia manual. Los juegos ignorados siguen disponibles en el panel y se pueden ocultar.
- Las listas públicas deben tener el formato `https://www.allkeyshop.com/blog/list/usuario/id/`. Una lectura incompleta conserva la última lista válida.

## Idiomas

La interfaz sigue el idioma de Playnite. Incluye español, inglés, alemán, francés, italiano, portugués de Brasil y portugués de Portugal. El idioma de respaldo es inglés. Si cambias de idioma, reinicia Playnite.

Para añadir un idioma, copia `Localization/en_US.xaml` con el código de idioma de Playnite, por ejemplo `nl_NL.xaml`. Traduce los valores y conserva las claves `LOCAKSWatcher` y los marcadores de formato. El empaquetado incluye los diccionarios de la carpeta. Añade el idioma y la etiqueta del botón de actualización a la prueba de idiomas.

## Consumo de red

1. Cada actualización descarga todas las páginas de las listas seleccionadas. Las URL repetidas se leen una sola vez por actualización.
2. Se reutilizan los mínimos anuales válidos de las versiones 0.2.4 y 0.2.5. Solo se pide el JSON de los juegos sin mínimo o cuyo mínimo ha salido de la ventana anual. Se comparte por ID. Un histórico válido sin observaciones se marca como consultado y vuelve a comprobarse en la rotación.
3. Tras completar los pendientes, Playnite renueva en segundo plano hasta **5 históricos por hora** entre todas las listas activas, primero los juegos sin mínimo y después los consultados hace más tiempo. Cada juego recibe un turno por ronda para que las respuestas vacías no acaparen las consultas. El turno persiste al reiniciar. La rotación utiliza las listas ya leídas por esta versión, sin descargar sus páginas. Funciona mientras Playnite esté abierto, aunque el intervalo general esté desactivado. Desactiva una lista para excluirla de la rotación.

En **Ajustes → Opciones avanzadas**, los cambios se guardan al aceptar. Cancelar descarta la edición. El botón de restablecimiento afecta solo a esta sección. Los valores iniciales también se usan al actualizar desde versiones sin estas opciones.

| Opción | Valor inicial | Efecto |
| --- | --- | --- |
| Históricos por hora | 30 | Tope adicional compartido durante los últimos 60 minutos. Con 0 se elimina este tope para completar pendientes. La rotación sigue limitada a cinco. |
| Espera entre peticiones | 10 s | Se aplica entre respuestas y nuevas peticiones, también al paginar. 0 elimina la espera adicional. |
| Tiempo máximo por petición | 25 s | Tiempo de espera de la respuesta. |
| Pausa inicial | 30 min | Suspende las consultas tras un fallo de conexión o error HTTP. |
| Pausa máxima | 480 min | Limita la pausa local. Se respeta cualquier espera mayor indicada por el servidor. |
| Pausa progresiva | Activada | Duplica la pausa con cada fallo consecutivo. Al desactivarla se usa la pausa inicial fija. |

Con 54 juegos y todos los mínimos guardados, una actualización necesita dos peticiones a la lista. Si faltan nueve históricos, se añaden nueve peticiones. El turno de fondo es independiente.

El panel muestra el final de una pausa. Los límites y la caché se guardan en la carpeta de datos de la extensión.

## Actualizar el complemento

**Buscar actualizaciones** consulta la última versión estable del repositorio oficial. **Detectar** es la opción inicial. Al arrancar Playnite, muestra un aviso si hay una versión superior y permite abrir GitHub. **Detectar e instalar** descarga el paquete al pulsar el aviso, comprueba el SHA-256 publicado por GitHub, el contenido y el manifiesto y abre el instalador normal de Playnite. **No detectar actualizaciones** mantiene disponible la búsqueda manual.

## Compilar y empaquetar

La [guía del catálogo de Playnite](catalog/README.md) explica cómo verificar la ficha y mantener el manifiesto de instalación al publicar versiones.

Windows, SDK de .NET con soporte WPF, referencias de .NET Framework 4.6.2 y Playnite con SDK 6.13 o posterior de la serie 6 y las bibliotecas de su distribución. La compilación utiliza los paquetes de NuGet PlayniteSDK 6.13.0, AngleSharp 0.9.9 y Newtonsoft.Json 10.0.3. El complemento utiliza los ensamblados que ya distribuye Playnite.

```powershell
dotnet build AllKeyShopPriceWatcher.csproj -c Release
.\Pack.ps1
# Para una instalación portátil
.\Pack.ps1 -Toolbox 'C:\Playnite\Toolbox.exe'
```

El script genera `dist/AllKeyShopWatcher_<versión>.pext` con la versión de `extension.yaml`.

## Verificación

La prueba de integración simula Playnite. Las capturas locales de históricos son archivos JSON del 13 de diciembre de 2026 con el ID del juego como nombre. No se distribuyen en el repositorio. La prueba en directo solo consulta la lista.

```powershell
dotnet build tests/Smoke.csproj -c Release
.\tests\bin\Release\net462\Smoke.exe --integration
.\tests\bin\Release\net462\Smoke.exe --languages .\dist\AllKeyShopWatcher_0.2.6.pext
.\tests\bin\Release\net462\Smoke.exe --samples '<carpeta de capturas>'
.\tests\bin\Release\net462\Smoke.exe --live '<URL de tu lista pública>'
```

El contrato de precios se comprobó con las respuestas de AllKeyShop y el proyecto comunitario de referencia. El complemento realiza la consulta directamente desde C#. [allkeyshop-api](https://github.com/sergioalmela/allkeyshop-api) · [Playnite Toolbox](https://api.playnite.link/docs/tutorials/toolbox.html)

## Licencia

[MIT](LICENSE). Las dependencias y referencias se acreditan en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
