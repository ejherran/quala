# Privacidad en Quala 3.23.0

Quala funciona en tu equipo. El proyecto no opera un servidor de traducción, no recoge estadísticas de uso de la aplicación y no recibe tus claves.

El selector **Traductor** de Inicio usa la configuración y las autorizaciones guardadas. Cambiar de traductor guarda tu elección sin hacer solicitudes a los proveedores ni reenviar la captura anterior. Si cambias de traductor o abres Ajustes, se cancela la captura pendiente y se descarta cualquier imagen que llegue tarde. Cancelar no retira el texto que ya se haya enviado. Para autorizar un servicio nuevo, abre **Ajustes → Traductores**.

## Actualizaciones

Si instalaste Quala desde Microsoft Store, Windows gestiona las actualizaciones a través de la tienda. La aplicación no hace consultas de versión a GitHub. Las siguientes opciones se aplican a las descargas de GitHub.

Al pulsar **Comprobar ahora** en Ajustes → General, Quala consulta por HTTPS la última versión estable de **ejherran/quala** en **api.github.com**. Si activas **Comprobar al iniciar Quala**, la misma consulta se hace una vez al abrir la aplicación, incluso con el traductor local. Está desactivada por defecto.

GitHub recibe la dirección IP de la conexión y el nombre de la aplicación. La comparación de versiones se hace en tu equipo. La consulta no incluye la versión instalada, capturas, texto, claves, correo ni un identificador de usuario. **Ver en GitHub** abre la página de la versión en tu navegador habitual.

## Captura y reconocimiento

Al iniciar una selección, Quala puede capturar en memoria la pantalla de cada monitor para mostrar la imagen fija. Recorta la región elegida y reconoce el texto en el equipo. La última región se recuerda durante la sesión. En macOS se usa un PNG temporal que se intenta borrar al terminar. Si el proceso se interrumpe, podría quedar ese archivo.

Para evitar repetir el reconocimiento, Quala compara la nueva captura con una huella de los píxeles de la última región compatible. Solo reutiliza el resultado durante los 15 segundos siguientes a la lectura si los píxeles y las dimensiones coinciden. La huella y una referencia débil al texto se mantienen en memoria hasta la siguiente lectura diferente, un cambio de proveedor, el vaciado de la caché o el cierre. Esta referencia permite que el sistema libere el texto cuando ya no esté en uso. El mecanismo no almacena la imagen ni escribe el texto original en disco.

Las capturas no se envían a los traductores. Copiar una frase la coloca en el portapapeles del sistema, que puede guardar historial o sincronizarlo según tu configuración.

## Ollama y LM Studio

Estos servidores son opcionales. Al elegir uno en Ajustes → Traductores, Quala consulta su lista de modelos en 127.0.0.1. Las consultas de modelos no incluyen texto ni imágenes. Si configuras un token de LM Studio, se envía a ese servidor, incluso al consultar la lista.

Al traducir se envían el texto reconocido o editado, una instrucción de traducción y el identificador del modelo al puerto local elegido. Quala evita los proxies, las redirecciones y los modelos identificados como remotos. Utiliza únicamente servidores de confianza. Su configuración determina si registran o reenvían peticiones. En la API nativa de LM Studio se solicita no guardar la conversación.

Quala guarda el puerto y el identificador de modelo por separado para cada servidor. El token opcional de LM Studio se protege como las demás claves. Quala recuerda si el modelo se configuró con token para solicitarlo de nuevo cuando falte en una sesión posterior. Puedes quitarlo desde «LM Studio» con «Borrar token», incluso si el servidor está apagado. Las traducciones de ambos servidores solo se guardan en memoria durante la sesión.

## Qué sale de tu equipo

El modo «Modo local» funciona sin red. Si activas un servicio externo, cada captura puede enviar el texto reconocido automáticamente, antes de que puedas corregirlo. Al volver a traducir se envía la versión editada. Evita seleccionar datos personales, confidenciales o que no tengas permiso para compartir.

Las solicitudes van directamente al proveedor por HTTPS. Este recibe tu dirección IP, el texto que necesita traducir y, si corresponde, tu clave de API. Las claves se envían únicamente a su proveedor. Se aplican sus condiciones de uso, conservación y privacidad. En Ajustes puedes consultar las condiciones de cada servicio antes de activarlo. Los enlaces externos abren el navegador solo al pulsarlos.

- MyMemory de Translated recibe cada fragmento y el correo opcional en la URL de la consulta. Las URL pueden quedar en registros del servicio. Quala solo utiliza la consulta de traducción.
- Google Translate recibe los fragmentos a través de Cloud Translation API. Puede aplicar cargos a tu proyecto.
- Gemini, Groq, OpenRouter y OpenAI reciben el texto seleccionado y una instrucción para traducirlo. Las respuestas automáticas pueden contener errores. En los servicios gratuitos de Gemini, Google puede usar el contenido para mejorar sus productos y someterlo a revisión humana.
- OpenRouter reenvía el texto a servidores del modelo elegido, que pueden conservarlo. «Consultar cuota» envía la clave a OpenRouter sin enviar texto. OpenAI recibe una solicitud con el almacenamiento de la respuesta desactivado. Esto no excluye posibles registros de seguridad del proveedor.

Una cuota agotada produce una traducción local. Cuando vence la pausa o se renueva la cuota, el servicio elegido puede volver a recibir texto. Quala nunca cambia a otra API por su cuenta. Para detener los nuevos envíos selecciona «Modo local» y guarda.

## Datos guardados y eliminación

**Diagnóstico de sesión.** Quala conserva en memoria hasta 64 eventos técnicos. Cada evento contiene la etapa, el resultado y, si está disponible, la duración. No incluye el texto, la imagen, las credenciales, el modelo, las rutas, las direcciones de red ni los mensajes internos de las excepciones. En Ajustes → General puedes ver una copia del registro junto con la versión. Quala no lo escribe en archivos ni lo envía. Se descarta al cerrar la aplicación. Si tú lo copias, el portapapeles del sistema puede conservar esa copia.

En Windows, el ZIP guarda los datos en %LOCALAPPDATA%\Quala. La edición de Microsoft Store usa una carpeta independiente llamada Quala.Store. Windows puede redirigirla al directorio LocalCache\Local del paquete dentro de %LOCALAPPDATA%\Packages\CrowGameStudio.quala_…\. Las ediciones no importan las credenciales ni los consentimientos de la otra. En Linux y macOS se usa la carpeta Quala en la ubicación LocalApplicationData que proporciona .NET.

- settings.json guarda las preferencias, la versión de las condiciones aceptadas para cada servicio y el correo opcional. Para proveedores de IA, la autorización también identifica el modelo. En Windows, las claves se protegen con DPAPI para la cuenta actual. La edición de Microsoft Store también protege el correo con DPAPI. Las descargas de GitHub guardan el correo en texto claro. En Linux y macOS las claves solo permanecen en la sesión.
- Si el archivo de ajustes está dañado y no se puede interpretar, al guardar se conserva una copia local llamada `settings.json.damaged-…`. Puede contener el correo y las claves protegidas que existían al producirse el daño. No se carga automáticamente ni se actualiza al borrar credenciales. Elimínala cuando ya no necesites recuperar datos.
- appearance.json guarda en tu equipo los nombres de los perfiles de apariencia, el perfil activo y los ajustes de presentación de cada uno, incluida la posición de la ventana flotante. Los perfiles no se envían a los proveedores. La vista previa usa la ilustración incluida en Quala.
- Los archivos de consumo guardan el periodo y el total, sin las frases. Se conservan al cerrar Quala.
- La caché de Google Cloud contiene traducciones cifradas con una clave derivada de tu clave de API. Los demás traductores usan memoria durante la sesión. Cada caché admite hasta 1.000 entradas.

En Ajustes → General puedes vaciar las cachés sin perder los contadores. Para quitar una credencial, abre Ajustes → Traductores, elige su proveedor y pulsa «Borrar clave», «Borrar correo» o «Borrar token». Cada botón aparece únicamente en la vista de su proveedor. También puedes quitar una clave anterior de Gemini desde «Gemini» en la edición general.

«Confirmar borrado» quita el dato de Quala de inmediato. Se mantienen las demás credenciales, las cachés y los contadores. Borrar una clave de API también retira la autorización de ese proveedor. Si borras la clave que necesita el traductor activo, Quala pasa al modo local. MyMemory puede seguir funcionando sin correo con su límite diario reducido.

Para eliminar todos los datos locales de una edición, cierra Quala y borra su carpeta de datos. Esto elimina también los contadores locales y no cambia los registros ni la facturación de los proveedores. Para revocar una clave o solicitar la eliminación de datos remotos, acude al proveedor correspondiente.

## Soporte

«Soporte en GitHub Issues» abre el navegador. Las incidencias del proyecto son públicas. No adjuntes credenciales, ajustes, direcciones de correo ni capturas privadas. Para comunicar una vulnerabilidad, sigue las instrucciones de SECURITY.md.
