# Avisos de terceros

Inventario de dependencias de terceros (constitución §4). Todas tienen licencia permisiva
(MIT / Apache-2.0); no se usa ninguna dependencia con licencia copyleft.

Antes de añadir una dependencia nueva hay que verificar su licencia y registrarla aquí.

| Dependencia | Uso en el proyecto | Licencia | Titular |
|---|---|---|---|
| [Microsoft.Maui.Controls](https://www.nuget.org/packages/Microsoft.Maui.Controls) | Framework de interfaz y APIs de plataforma (`Launcher`, `Share`, `Preferences`, `Email`, `Browser`, `Clipboard`) | MIT | Microsoft Corporation |
| [Microsoft.Extensions.Logging.Debug](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Debug) | Trazas de depuración, solo en configuración Debug | MIT | .NET Foundation y colaboradores |
| [Xamarin.AndroidX.Media3.ExoPlayer](https://www.nuget.org/packages/Xamarin.AndroidX.Media3.ExoPlayer) (AndroidX Media3, [código fuente](https://github.com/androidx/media)) | Reproductor de música y vídeo de los visores: ExoPlayer lee MP4 fragmentado, MKV/WebM, VP9, AV1 y Opus con los descodificadores del dispositivo. Trae `Media3.Common`, `Media3.Extractor`, `Media3.Decoder`, `Media3.DataSource` y `Media3.Container` | Apache-2.0 | The Android Open Source Project / .NET for Android |
| [Xamarin.AndroidX.Media3.UI](https://www.nuget.org/packages/Xamarin.AndroidX.Media3.UI) | `PlayerView`: la superficie donde se ve el vídeo (sin sus controles) | Apache-2.0 | The Android Open Source Project / .NET for Android |
| Xamarin.AndroidX.Lifecycle.\*, Xamarin.AndroidX.Collection.Ktx, Xamarin.AndroidX.SavedState.SavedState.Ktx | Dependencias de MAUI y de Media3; se fijan en el csproj a la versión que pide Media3 para no mezclar dos versiones de la misma biblioteca | Apache-2.0 | The Android Open Source Project / .NET for Android |
| [Xamarin.AndroidX.Core](https://www.nuget.org/packages/Xamarin.AndroidX.Core) | `ViewCompat` y `WindowCompat` para aplicar los *insets* de las barras del sistema en `MainActivity`. Llega como dependencia transitiva de .NET MAUI | Apache-2.0 | The Android Open Source Project / .NET for Android |
| [SharpCompress](https://www.nuget.org/packages/SharpCompress) | Descomprimir ZIP, 7z, BZ2, XZ y ZST | MIT | Adam Hathcock y colaboradores |
| [SharpZipLib](https://www.nuget.org/packages/SharpZipLib) | Descomprimir ZIP con contraseña | MIT | ICSharpCode y colaboradores |

## APIs del sistema operativo

El uso de APIs de Android (`Android.OS.Environment`, `Android.Provider.Settings`,
`Android.Widget.Toast`) no contamina la licencia del proyecto (constitución §4).

## Código propio

El resto del código es de desarrollo propio y se publica bajo la licencia MIT del proyecto
(ver [LICENSE](LICENSE)). No se ha forkeado ni vendorizado código de terceros.
