# Quala en Microsoft Store

## Datos para Partner Center

| Campo | Valor |
| --- | --- |
| Nombre visible | Quala |
| Editor | Crow Game Studio |
| Precio | Gratis |
| Dispositivo | PC con Windows 10 (compilación 19041 o posterior) o Windows 11, x64 |
| Idioma de la ficha y la interfaz | Español (España) |
| Categoría propuesta | Productividad |
| Soporte | https://github.com/ejherran/quala/issues |
| Web y código fuente | https://github.com/ejherran/quala |
| Privacidad | https://github.com/ejherran/quala/blob/main/PRIVACY.md |
| Licencia de Quala | GPL-3.0-or-later, https://github.com/ejherran/quala/blob/main/LICENSE |
| Distribución | Microsoft Store y paquetes portátiles de GitHub |

## Descripción corta

Selecciona texto en inglés en tu pantalla y lee la traducción en español sin salir de la aplicación que estás usando. Funciona sin conexión.

## Descripción

¿Qué dice ese diálogo del juego? Pulsa F7, arrastra sobre una frase en inglés y Quala te mostrará la traducción en español. También puedes usarlo con un documento, una página web o una imagen donde no puedas copiar el texto.

El modo local incluye el reconocimiento de texto y la traducción. Puedes usarlo desde el primer momento, sin cuenta, sin claves y sin conexión. Prueba con la frase del castillo en la pantalla de inicio.

Para seguir una conversación, pulsa Mayús + F7 cada vez que cambie el texto en la misma zona. Elige entre una tarjeta con ambos idiomas y subtítulos. Ajusta la letra, el fondo y la posición, y guarda un perfil para cada uso.

Las capturas se procesan en tu equipo. Si activas un traductor externo, recibirá el texto reconocido o editado. Algunos servicios requieren cuenta o clave y pueden cobrar por el uso. Quala es gratis. También puedes conectar Ollama o LM Studio si ya los tienes instalados.

La traducción automática puede contener errores. En juegos a pantalla completa exclusiva, prueba el modo de ventana sin bordes. Selecciona texto de un solo monitor cada vez.

## Características

- Reconocimiento de texto en pantalla y traducción del inglés al español sin conexión.
- Atajo configurable y repetición de la última selección.
- Corrección del texto reconocido y copia del original o la traducción.
- Tarjeta bilingüe, subtítulos y perfiles de apariencia.
- Traductores externos y servidores locales opcionales.

Palabras clave sugeridas para la búsqueda

`traductor de pantalla` · `OCR` · `inglés a español` · `traducción sin conexión` · `subtítulos` · `traducir juegos` · `captura de texto`

## Material de la ficha

Usa `Quala-300.png` como icono cuadrado y `Quala-1920x1080.png` como imagen promocional 16:9 opcional. Sube los PNG de `screenshots` en este orden. Cada pie de foto es opcional.

| Imagen | Pie de foto |
| --- | --- |
| 01-traduccion | Selecciona una frase en inglés y lee el original y la traducción en español. |
| 02-modo-local | Traduce sin conexión con los modelos incluidos en Quala. |
| 03-apariencia | Crea perfiles y elige la fuente y el tamaño del texto. |
| 04-subtitulos | Ajusta el color, el contorno y el fondo de los subtítulos en la vista previa. |
| 05-atajos | Elige la tecla de captura y combínala con Mayús para repetir la última selección. |

## Novedades de la primera edición

Quala llega a Microsoft Store con traducción local integrada, actualizaciones desde la tienda y ajustes independientes de la edición portátil.

## Notas para certificación (inglés)

Quala is a desktop utility for English-to-Spanish screen translation. No account, product key, network connection or external service is needed to test the built-in engine. Launch Quala, keep “Modo local” selected, press F7 (or the shortcut shown in the window) and drag around “Find the key to the castle.” in the included illustration. The expected result is “Encuentra la llave del castillo.” Press Esc to dismiss it. Shift plus the same shortcut reads that region again. The minus button minimizes to the tray. The main window's X exits the app.

Screenshots stay on the device. Online translation is optional and requires user consent. Only enable it with test content and your own provider credentials where required. To test a keyless service, open Ajustes → Traductores, select MyMemory, leave email blank, read and accept the terms and save. Re-select Modo local on the home screen to stop sending text. The restricted professional Gemini integration cannot be activated in this edition.

## Justificación de runFullTrust (inglés)

Quala is a packaged Win32 desktop app built with .NET and Avalonia. It runs at the current user's integrity level without elevation. It uses RegisterHotKey to start or repeat a selection on request, GDI to capture the screen in memory, topmost windows to display the result over other desktop apps, and a notification area icon. It performs OCR locally. It does not continuously record the screen or log keystrokes. Windows DPAPI protects saved API keys and the optional MyMemory email for the current user. Microsoft Store handles app updates.

## Antes de enviar

- Confirma que el nombre reservado coincide exactamente con Quala, incluidos los caracteres en mayúscula. La identidad técnica de la aplicación es CrowGameStudio.quala.
- Elige los mercados y la fecha. Para controlar el estreno, selecciona la opción de publicar manualmente después de la certificación.
- Comprueba con una sesión pública que la política de privacidad actualizada, el soporte y el código fuente de esta versión están disponibles. Conserva el ZIP de fuentes correspondiente y los avisos de terceros junto a la distribución de GitHub.
- Responde al cuestionario de clasificación según la funcionalidad efectiva. La aplicación traduce texto elegido por el usuario. No incorpora chat entre usuarios, publicidad, compras integradas ni juegos. Declara las conexiones opcionales y las funciones de IA donde se soliciten. La clasificación la determina el cuestionario.
- Revisa los servicios externos, sus condiciones por mercado y los posibles costes. No adjuntes claves, configuraciones ni imágenes privadas.
- Completa las pruebas de RELEASE.md. Carga solo el MSIX en Paquetes. Usa el icono y las capturas en la ficha. Revisa las declaraciones y envía a certificación.
