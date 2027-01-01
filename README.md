# Quala 3.23.0

Quala traduce del inglés al español el texto que selecciones en pantalla. Pulsa **F7**, arrastra sobre una frase y lee la traducción en una ventana superpuesta. Funciona con documentos, páginas web, aplicaciones y juegos.

**El modo local funciona sin conexión, sin cuenta y sin claves.** Usa modelos ligeros de reconocimiento y traducción. También puedes activar servicios externos, entre ellos Google Translate mediante [Cloud Translation API](https://cloud.google.com/translate). Al elegir un servicio externo se envía el texto reconocido. Las capturas se procesan en tu equipo.

[Soporte en GitHub Issues](https://github.com/ejherran/quala/issues) · [Privacidad](PRIVACY.md) · [Licencia](LICENSE) · [Avisos de terceros](THIRD_PARTY_NOTICES.md) · [Compilar y probar](#compilar-y-probar) · [Colaborar](CONTRIBUTING.md) · [Seguridad](SECURITY.md)

## Primer uso en Windows

1. Si ya hay otra versión abierta, selecciona **Salir** en su icono de la bandeja para liberar los atajos. Si instalaste Quala desde Microsoft Store, ábrelo desde Inicio. Para la edición portátil, extrae todo el ZIP de Windows y abre **Quala.exe**. Cuando una tecla está ocupada, Quala muestra la alternativa que pudo registrar.
2. Pulsa **F7** y arrastra alrededor de la frase de la ilustración. Deja un pequeño margen alrededor de las letras. La imagen queda fija mientras seleccionas, aunque la aplicación que estás usando puede seguir activa.
3. Lee el original y el resultado. En la tarjeta compacta puedes corregir el inglés y pulsar **Ctrl + Entrar** para repetir la traducción. Usa el icono de copiar junto a cada idioma.
4. Pulsa **Esc** para cerrar la tarjeta o cancelar la selección. Con **Mayús + F7** vuelves a leer la misma región. Elige otra tecla entre F2 y F11 en **Ajustes → General** si la necesitas.

El botón **−** minimiza Quala en la bandeja de Windows. La **×** de la ventana principal cierra el programa. Selecciona texto de un monitor cada vez. Si el juego oculta la superposición, prueba el modo de ventana sin bordes.

## Inicio y ajustes

En Inicio, elige el **Traductor** y el **Perfil** que quieras usar en la próxima captura. Quala guarda cada cambio al instante. El lápiz junto a cada selector abre sus ajustes. Si abres Ajustes o cambias de traductor durante una captura, Quala cancela la selección pendiente. Vuelve a pulsar la tecla de captura para usar el nuevo traductor.

**Modo local** siempre está disponible. El selector de traductores también ofrece los servicios que hayas autorizado y que tengan las credenciales necesarias en esta sesión. MyMemory admite el uso sin correo. Ollama y LM Studio aparecen cuando has guardado un modelo. Quala no contacta con los servidores al cambiar de traductor. Si un servicio agota su cuota, sigue seleccionado y Quala usa el modo local mientras dure el límite.

El botón de ajustes en la esquina superior derecha abre una ventana más amplia. El menú lateral permite cambiar de sección y mantener los cambios pendientes mientras consultas las demás opciones.

| Sección | Qué puedes hacer |
| --- | --- |
| General | Asignar la tecla de captura, consultar los atajos, comprobar actualizaciones, vaciar la caché y revisar el diagnóstico. |
| Traductores | Elegir un proveedor, configurar su acceso y consultar sus condiciones. |
| Apariencia | Editar perfiles, ver el resultado y ajustar la tarjeta o los subtítulos. |
| Acerca de | Consultar la versión, la privacidad y la licencia sin salir de Quala. |

Guarda cada sección con su propio botón. Al volver a Inicio se descartan las ediciones pendientes. Vaciar la caché y confirmar el borrado de una credencial tienen efecto inmediato.

### Actualizaciones

**Microsoft Store** gestiona las actualizaciones de su edición gratuita. Esta edición no consulta las versiones de GitHub. Cada distribución conserva por separado tus ajustes, autorizaciones, perfiles y contadores. Al cambiar de edición, vuelve a configurar los servicios opcionales que quieras usar.

**Descargas de GitHub**

Abre **Ajustes → General → Actualizaciones** y pulsa **Comprobar ahora** para consultar la [última versión estable de Quala en GitHub](https://github.com/ejherran/quala/releases/latest). Si prefieres recibir el aviso al abrir la aplicación, activa **Comprobar al iniciar Quala** y pulsa **Guardar cambios**. Esta opción viene desactivada.

Si hay una versión más reciente, verás un aviso en Inicio. Pulsa **Ver en GitHub** para leer las novedades y descargar el paquete de tu plataforma. Puedes cerrar el aviso y volver al enlace desde General. La descarga y la instalación son manuales.

### Diagnóstico de sesión

Si algo falla, abre **Ajustes → General → Ver registro**. La primera fila indica la versión. Las demás muestran hasta 64 eventos recientes, con la etapa, el resultado y la duración en milisegundos cuando se midió. Los más recientes aparecen primero. Puedes seleccionar y copiar el contenido. Oculta y vuelve a abrir el registro para actualizarlo.

Los eventos se mantienen en memoria hasta que cierres Quala. El registro excluye las capturas, las frases, los nombres de los modelos, las claves, los correos, las rutas y las direcciones de red. Si la traducción falla mientras se usa el respaldo local, comprueba los modelos de Quala. Si ves un resultado sin confirmar, el contador conserva la reserva porque el proveedor pudo procesar el texto.

## Personalizar la ventana de traducción

Desde la ventana principal, usa **Perfil** para cambiar de apariencia al instante. Quala recuerda tu elección al cerrar y aplica el perfil a las próximas capturas. Si actualizas desde una versión anterior, encontrarás tu configuración en **Predeterminado**.

### Guardar perfiles

1. Abre **Ajustes → Apariencia** o pulsa el lápiz en Inicio. La vista previa y los botones para cancelar o guardar siguen visibles mientras recorres los ajustes.
2. Pulsa **Nuevo perfil**, escribe un nombre y pulsa **Crear**. Se copia la apariencia de la vista previa, incluidos los cambios que acabas de probar. El perfil de origen conserva su estilo anterior.
3. Ajusta el perfil y pulsa **Guardar apariencia**. También puedes editar varios perfiles antes de guardar. Se aplicará el último que hayas seleccionado en el editor. **Cancelar** descarta todos los cambios de esa sesión de edición.

El lápiz permite cambiar el nombre y la papelera pide confirmación para eliminar un perfil. Siempre se conserva al menos uno. Cada perfil recuerda sus propios ajustes de tarjeta y subtítulos, el tamaño, la ubicación y la última posición flotante. El traductor, las credenciales, las cuotas y los atajos se mantienen al cambiar de perfil.

### Ajustes de cada perfil

- **Tamaño y posición.** Ajusta por separado el ancho y el alto máximos, del 10 % al 100 %. Los valores iniciales son 65 % de ancho y 40 % de alto. La vista previa muestra el espacio máximo. La tarjeta y los subtítulos pueden ocupar menos si el texto es corto. Quala reserva espacio para los controles y al menos una línea, y mantiene la ventana dentro del área útil de la pantalla.
- **Marco.** Elige en **Texto** si usas tarjeta o subtítulos y abre **Marco**. Cada modo conserva sus ajustes. Puedes cambiar los cuatro márgenes internos por separado de 0 a 48 px. Cuando el cierre o las esquinas necesitan más espacio, la vista previa indica el margen que se aplica.
- **Borde y esquinas.** Elige un grosor de 0 a 8 px y un radio de 0 a 32 px. Con grosor cero se oculta el borde y con radio cero las esquinas son rectas. Usa **Auto** para adaptar el color del borde al fondo, elige una muestra o escribe un valor hexadecimal como `#82B5FF`.
- **Barra de desplazamiento.** Elige el color del indicador con la paleta o un código hexadecimal. El carril cambia de contraste según el color. La pestaña **Marco** usa un texto largo para que puedas probar la barra antes de guardar.
- **Ventana de referencia.** En Windows, Quala mide la ventana situada bajo el centro de la selección en cada captura. Si no puede identificarla, usa el área útil de la pantalla, como en Linux y macOS. El porcentaje se aplica a la ventana completa, independientemente del tamaño del recorte.
- **Textos largos.** Cuando el texto supera el alto disponible aparece una barra a la derecha. Usa la rueda, arrastra el indicador o haz clic en el carril para avanzar o retroceder por páginas. Cada traducción comienza arriba.
- **Modo de subtítulos.** Actívalo en **Texto** para mostrar la traducción sin cabecera ni rótulos de idioma. En **Colores** puedes elegir los colores del texto y del contorno y ajustar el grosor de 0 a 6 px. El valor 0 quita el contorno. Las traducciones de Google Translate llevan la [insignia oficial compacta](https://docs.cloud.google.com/translate/attribution) abajo a la derecha. Permanece visible al desplazarte por el texto. Consulta los avisos de consumo en la ventana principal.
- **Alineación de subtítulos.** Elige **Izquierda**, **Centrado**, **Derecha** o **Justificado**. La justificación reparte el espacio entre palabras y deja la última línea de cada párrafo a la izquierda. La opción predeterminada, **Automática**, centra hasta tres líneas y alinea a la izquierda los textos más largos.
- **Interlineado de subtítulos.** Ajusta la altura de cada línea del 100 % al 220 % del tamaño de letra. El valor inicial es 150 %. Junto al porcentaje se muestra la altura efectiva en píxeles. Si aparece «mín.», Quala reserva espacio para los acentos, las letras que bajan de la línea y el contorno. La tarjeta conserva su propio formato.
- **Fondo de subtítulos.** Activa esta opción si quieres un fondo tras el texto. Elige un color y ajusta su transparencia de 0 % (opaco) a 100 % (invisible). Los subtítulos empiezan sin fondo ni borde. Si personalizas el marco, puedes mantener el borde incluso con fondo transparente. Quala conserva por separado el fondo de la tarjeta normal.
- **Cerrar subtítulos.** Pasa el puntero sobre el texto y pulsa la **×** de la esquina superior derecha. El botón aparece dentro del margen sin desplazar el texto. Puedes hacer clic derecho sobre el subtítulo o pulsar **Esc** si la ventana tiene el foco. En modo flotante arrastra el texto con el botón izquierdo para moverlo.
- **Posición.** El modo **Flotante** empieza junto a la selección. Arrastra la barra superior de la traducción y Quala recordará dónde la dejaste, incluso al reiniciar. Si eliges **Arriba**, **Abajo**, **Izquierda** o **Derecha**, la ventana se centra en ese borde de la pantalla donde hiciste la captura. En Wayland, el compositor puede determinar la posición final.
- **Texto.** Desactiva **Mostrar el texto original** para leer solo el español. Actívalo de nuevo para copiar o corregir el inglés.
- **Fuente y tamaño.** Elige la fuente predeterminada o una de las instaladas y un tamaño de traducción de 12 a 40. El original se muestra un poco más pequeño. Si falta la fuente elegida, Quala usa la predeterminada.
- **Grosor de la fuente.** En **Texto**, activa **Modo de subtítulos** y abre **Grosor** junto a la fuente. El valor inicial es **Negrita**. Elige **Normal** para quitarla. Las demás opciones dependen de la fuente. Si la cambias, Quala selecciona el grosor disponible más cercano. El grosor del contorno se ajusta por separado.
- **Fondo.** En **Colores**, elige una muestra o escribe un color hexadecimal como `#193459`. La transparencia va de 0 % a 100 % y afecta solo al fondo. Quala ajusta el color de la letra según el fondo elegido. Si la imagen detrás de la ventana dificulta la lectura, reduce la transparencia.

Para recuperar los ajustes iniciales y olvidar la posición flotante del perfil seleccionado, pulsa **Restablecer** y después **Guardar apariencia**.

## Texto y contexto

Quala conserva el original editable y prepara una copia para el traductor. Intenta unir las líneas de una misma oración, incluso cuando el renglón termina en una coma. Mantiene separados los títulos, los elementos de una lista y los párrafos delimitados por líneas en blanco. Si detecta mal un salto, corrige el original y pulsa **Ctrl + Entrar**. Una línea en blanco permite separar dos bloques de forma explícita.

Al abrir Quala, los modelos de reconocimiento de texto (OCR) se cargan en segundo plano con cualquier proveedor y ocupan memoria desde el inicio. La precarga no captura la pantalla ni envía datos. Puedes pulsar **F7** de inmediato. Si la carga sigue en curso, el reconocimiento solo espera el tiempo que falte.

Si tienes seleccionado **Modo local**, Quala carga el traductor ligero en paralelo con el OCR. Al guardar otro proveedor, Quala espera a que termine la traducción en curso y libera el modelo ligero. El OCR y las cachés siguen disponibles. Al volver a elegir **Modo local** y guardar, el traductor se carga en segundo plano.

Cuando se agota la cuota de un servicio externo, Quala carga el traductor ligero bajo demanda. Los números, algunos comandos en mayúsculas y las traducciones en caché pueden resolverse sin cargarlo. El modelo de respaldo se libera tras dos minutos sin usarlo, al cambiar de proveedor o cuando el servicio vuelve a traducir correctamente. La siguiente frase que necesite el modelo puede tardar algo más. Si eliges **Modo local**, permanece precargado.

La lectura de una captura puede empezar mientras se espera la respuesta de un proveedor. Cada repetición captura la región de nuevo. Si los píxeles coinciden exactamente y el texto anterior sigue disponible, Quala puede reutilizar el reconocimiento durante 15 segundos. El reconocimiento y la caché de traducciones son independientes.

El traductor ligero trabaja en la CPU. Para mantener el tratamiento y la concordancia de los pronombres, puede traducir juntas hasta tres oraciones cortas del mismo bloque. Si pierde una separación, vuelve a traducir las oraciones por separado. Ese segundo intento puede tardar algo más. Revisa las cifras, las instrucciones y los términos ambiguos en el original.

Las instrucciones para los servicios de IA piden deducir el tema y el tono del texto, mantener el tratamiento y respetar los nombres propios y la estructura.

## Traductores y privacidad

Para configurar un proveedor, pulsa el lápiz junto a **Traductor** o abre **Ajustes → Traductores**, elige una opción y pulsa **Guardar traductor**. Antes de activar un servicio externo, revisa sus condiciones, la [privacidad](PRIVACY.md) y confirma el envío. Usa una cuenta propia y selecciona únicamente contenido que tengas derecho a compartir. Los enlaces se abren en el navegador del sistema. La traducción se hace en la aplicación.

**Guardado de límites.** Al guardar se validan también los límites de los demás proveedores que editaste. Si un campo es inválido, Quala te lleva a ese proveedor para corregirlo y mantiene la configuración anterior. Puedes editar el límite de Google y guardar con el modo local seleccionado sin perder el cambio.

**Autorización por proveedor.** Al pulsar **Guardar traductor**, Quala recuerda las casillas que marcaste o desmarcaste para cada servicio. Se conservan al cambiar de traductor, usar el modo local y reiniciar Quala. Si cambian las condiciones o el modelo de un servicio de IA, tendrás que confirmar de nuevo ese servicio. Para retirar una autorización, desmarca su casilla, elige otro traductor o el modo local y guarda.

Si actualizas desde una versión anterior a la 3.16.1, se conserva la autorización vigente del proveedor activo. Esas versiones solo guardaban una autorización. Si falta la de otro proveedor, tendrás que marcarla una vez al volver a elegirlo.

Para quitar una credencial, abre **Ajustes → Traductores** y elige el proveedor al que pertenece. Si Quala conserva ese dato, verás **Borrar clave**, **Borrar correo** (MyMemory) o **Borrar token** (LM Studio). Al pulsar **Confirmar borrado**, el cambio se aplica de inmediato en Quala. Se conservan los contadores y las demás credenciales. Si el traductor activo requiere la clave que borraste, Quala vuelve a **Modo local**.

- **Modo local** es la opción inicial. El reconocimiento y la traducción funcionan sin internet.
- **MyMemory** traduce sin clave de API. Deja vacío el campo de correo para usarlo de forma anónima. Los [límites publicados por MyMemory](https://mymemory.translated.net/doc/usagelimits.php) son de 5.000 caracteres diarios sin correo y 50.000 con un correo válido. Si lo indicas, Quala guarda el correo en los ajustes locales y lo incluye en las consultas a MyMemory. Quala divide los textos largos en fragmentos de hasta [500 bytes UTF-8](https://mymemory.translated.net/doc/spec.php). Evita enviar textos sensibles y revisa las [condiciones del servicio](https://mymemory.translated.net/terms-and-conditions).
- **Google Translate** ofrece traducción automática mediante [Cloud Translation API](https://cloud.google.com/translate). Requiere una [clave de API](https://cloud.google.com/translate/docs/authentication) y puede generar [cargos por uso](https://cloud.google.com/translate/pricing). Los resultados incluyen la insignia de Google Translate, también al usar la caché. Si falla la petición, pulsa **Traducir en el equipo** para traducir esa frase sin cambiar tu preferencia.

### Ollama y LM Studio en tu equipo

Puedes usar un modelo local de tu elección. El traductor ligero **Modo local** sigue siendo la opción inicial. Quala no instala modelos ni inicia los servidores por su cuenta.

1. Abre **Ollama** o ejecuta `ollama serve`. Para **LM Studio**, inicia el servidor desde **Developer** o ejecuta `lms server start`. Instala al menos un modelo de texto en el programa que elijas.
2. En **Ajustes → Traductores**, selecciona **Ollama** o **LM Studio**. Quala consulta automáticamente los modelos locales. Se conecta a `127.0.0.1` por el puerto 11434 para Ollama o 1234 para LM Studio. Si usas otro puerto, cámbialo. Si has activado la autenticación en LM Studio, introduce su token local. Pulsa **Actualizar lista** después de cualquier cambio.
3. Elige un modelo en el desplegable y pulsa **Guardar traductor**. Prueba con **F7**. La primera traducción puede tardar mientras el servidor carga el modelo en RAM o en la memoria de la tarjeta gráfica. Si desactivaste la carga automática en LM Studio, carga el modelo allí.

Quala recuerda una elección independiente para cada servidor y muestra el modelo activo en la ventana principal. La lista se obtiene del servidor sin traducir ni descargar nada. Cuando añadas modelos, pulsa **Actualizar lista**. Si falta el modelo elegido o se interrumpe el servicio, puedes usar el traductor ligero para esa frase sin cambiar tu selección. Los servidores locales no consumen las cuotas de las API externas.

Se consultan los [modelos de Ollama](https://docs.ollama.com/api/tags) y los [modelos de texto de LM Studio](https://lmstudio.ai/docs/developer/rest/list). Para instalaciones antiguas de LM Studio, Quala también admite la API compatible con OpenAI. Usa servidores de confianza. Si necesitas garantizar que Ollama solo use el equipo local, consulta cómo [desactivar la nube en Ollama](https://docs.ollama.com/faq).

### Traducción con IA en línea

En **Ajustes → Traductores**, elige un proveedor y pulsa **Obtener clave** para abrir su página en el navegador. Pega la clave del servicio elegido, ajusta el límite diario de solicitudes y pulsa **Guardar traductor**.

| Proveedor y clave | Modelo | Límite diario inicial de Quala | Reinicio del contador |
| --- | --- | ---: | --- |
| [Gemini en AI Studio](https://aistudio.google.com/apikey) · Edición profesional | Gemini 3.1 Flash-Lite | 20 solicitudes | Medianoche del Pacífico |
| [Groq](https://console.groq.com/keys) | GPT-OSS 20B de OpenAI | 100 solicitudes | Medianoche local |
| [OpenRouter](https://openrouter.ai/settings/keys) | Gemma 4 26B A4B IT · Gratis | 50 solicitudes | Medianoche UTC |
| [OpenAI · API de pago](https://platform.openai.com/api-keys) | [GPT-6 Luna](https://developers.openai.com/api/docs/models/gpt-6-luna) | 50 solicitudes | Medianoche local |

**Estos valores son límites locales editables.** Las cuotas reales pueden variar según la cuenta, el modelo, los tokens y la frecuencia de uso. Comprueba tu plan. Con facturación activa, Gemini y Groq pueden generar cargos desde la primera consulta.

- **Gemini** está reservado a despliegues profesionales de acceso restringido. Sus [condiciones](https://ai.google.dev/gemini-api/terms) requieren usuarios de al menos 18 años y excluyen clientes dirigidos a menores o a los que sea probable que accedan. Solo se permite en [regiones admitidas](https://ai.google.dev/gemini-api/docs/available-regions) y al ofrecer el cliente en el EEE, Suiza o el Reino Unido se exigen servicios de pago. En el nivel gratuito Google puede revisar el texto y usarlo para mejorar sus productos. La edición general conserva el código y permite eliminar una clave anterior, pero impide activar Gemini.
- **Groq** exige una edad mínima de 18 años. Ejecuta GPT-OSS 20B en su API. Consulta los [límites del plan gratuito](https://console.groq.com/docs/rate-limits).
- **OpenRouter** requiere 18 años. Se solicita únicamente [Gemma 4 26B gratuito](https://openrouter.ai/google/gemma-4-26b-a4b-it:free) para que puedas revisar las condiciones del modelo antes del envío. OpenRouter puede elegir distintos servidores de ese modelo. Quala solicita precio cero para la entrada, la salida y la petición. Consulta los [límites de OpenRouter](https://openrouter.ai/docs/api/reference/limits).
- **OpenAI requiere una API de pago.** [Configura la facturación](https://platform.openai.com/account/billing/overview) y [crea una clave de API](https://platform.openai.com/api-keys) para el proyecto que quieras usar. La [facturación de la API es independiente de ChatGPT](https://help.openai.com/en/articles/9039756-managing-billing-for-chatgpt-and-the-api-platform). El coste depende de los tokens de entrada y salida. Las 50 solicitudes iniciales son un límite diario de Quala. Cada traducción enviada puede generar cargos. Para activar OpenAI tienes que seleccionarlo y guardar su clave.

Para las API de IA en línea, Quala envía el texto de cada selección en una sola petición HTTPS para conservar el contexto. La respuesta puede contener errores. Puedes corregir el original y pulsar **Ctrl + Entrar**. Evita seleccionar información privada. Las imágenes y el reconocimiento de caracteres se quedan en el equipo.

### Cuotas y privacidad

El selector muestra el proveedor elegido. La tarjeta de traducción indica quién tradujo esa selección. Si se alcanza un límite, Quala traduce en el equipo y muestra el motivo y el tiempo de espera en la ventana principal. Una vez terminada la pausa, la siguiente captura vuelve a usar el servicio elegido. Quala nunca activa otro servicio externo por su cuenta.

En **Ajustes → Traductores → OpenRouter → Consultar cuota** puedes ver las solicitudes gratuitas que [OpenRouter informa para tu cuenta](https://openrouter.ai/docs/api/reference/limits). La consulta usa tu clave y no envía el texto seleccionado. El contador principal mide el uso de Quala en este equipo. Una solicitud rechazada se descuenta de ese contador. Incluso con saldo diario, un modelo gratuito puede saturarse o el servicio puede limitar las solicitudes por minuto.

Quala respeta los plazos de reintento del proveedor. Para [errores temporales de OpenRouter](https://openrouter.ai/docs/api/reference/errors-and-debugging) sin plazo indicado, espera tres segundos. Si OpenRouter indica que se agotó la cuota gratuita diaria sin especificar una hora, espera a medianoche UTC. Para otros servicios la espera predeterminada es de un minuto, o 15 minutos para MyMemory y los límites de crédito o presupuesto. Los límites diarios explícitos de Google Cloud Translation se reintentan a partir de la medianoche del Pacífico. La pausa indicada por el servicio dura como máximo hasta que cierres la aplicación. El consumo registrado se conserva. Los errores de configuración, como una clave incorrecta, muestran un aviso y permiten traducir manualmente en el equipo.

Si configuraste LM Studio con un token de sesión, al reiniciar se conserva el modelo y tendrás que volver a introducir el token en **Ajustes → Traductores**. Mientras falte, el selector de Inicio omite ese servidor. Si usabas acceso anónimo, puedes seguir usándolo.

En Windows, la edición portátil conserva los ajustes en `%LOCALAPPDATA%\Quala\settings.json`. La edición de Microsoft Store usa su propia carpeta `Quala.Store` y protege también el correo opcional de MyMemory con DPAPI. En las descargas de GitHub ese correo se guarda como texto. En ambas ediciones de Windows las claves están protegidas con DPAPI para tu cuenta. En los otros sistemas las claves duran una sesión.

Si se daña solo el campo del atajo, Quala recupera los demás ajustes e intenta usar F7. Si no puede interpretar el archivo, se inicia en local. Al guardar, conserva el original en `settings.json.damaged-…`. Si otro proceso bloquea o sustituye el archivo, Quala evita sobrescribirlo. Vuelve a abrir la aplicación cuando el archivo esté disponible.

## Consumo y caché

La ventana principal muestra el contador del servicio que hayas elegido. Al llegar al **80 %**, la tarjeta de traducción muestra un aviso y la barra cambia a ámbar.

| Servicio | Límite de caracteres | Aviso | Reinicio del contador |
| --- | ---: | ---: | --- |
| MyMemory sin correo | 5.000 | 4.000 | Cada día a medianoche, hora local |
| MyMemory con correo válido | 50.000 | 40.000 | Cada día a medianoche, hora local |
| Google Translate | 450.000 por defecto | 360.000 por defecto | Primer día del mes en [hora del Pacífico](https://cloud.google.com/billing/docs/how-to/reports) |

En **Ajustes → Traductores → MyMemory**, escribe o elimina el correo y pulsa **Guardar traductor**. El límite se ajusta automáticamente y se conserva el consumo del día. Por ejemplo, si ya usaste 4.000 caracteres y añades tu correo, te quedan 46.000. Si retiras el correo después de usar más de 5.000, las frases nuevas se traducirán en el equipo hasta que vuelva a haber saldo.

En **Ajustes → Traductores → Google Translate → Límite mensual de caracteres**, escribe el límite y pulsa **Guardar traductor**. Puedes introducir `450000` o `450.000`. Cambiar de clave o modificar el límite conserva el consumo mensual. Mantén también las [cuotas del proyecto en Google Cloud](https://docs.cloud.google.com/translate/quotas?hl=es-419) para controlar el gasto.

Si una selección supera el saldo, Quala la traduce entera en el equipo. Una frase más corta puede aprovechar lo que queda. Al agotar el límite, las frases nuevas se traducen localmente. Quala vuelve a usar el servicio elegido cuando se renueva el saldo y termina cualquier pausa indicada por el proveedor.

**Los contadores estiman el consumo de Quala en este equipo.** La cuota del servicio puede renovarse a otra hora o agotarse antes si utilizas otras aplicaciones o dispositivos. Quala cuenta los [caracteres Unicode, incluidos los espacios](https://cloud.google.com/translate/pricing), para Google Cloud y MyMemory. Para los servicios de IA cuenta solicitudes. Reserva el consumo antes de enviar. Si cancelas durante la reserva, Quala evita el envío y libera la reserva. Una vez iniciada la solicitud, solo la descuenta ante un rechazo confirmado. Si se pierde la respuesta o el servicio devuelve un error HTTP 408, 500, 502 o 504, se conserva la reserva por precaución. Si Google devuelve un lote incompleto, Quala descarta ese lote antes de añadirlo a la caché y ofrece traducir en el equipo. No repite el envío automáticamente. Si falla la lectura o la escritura del contador, usa el modo local.

Cada traductor tiene una caché independiente de hasta 1.000 entradas. La IA reutiliza selecciones completas idénticas con la misma clave. El modo local, MyMemory y los proveedores de IA mantienen sus cachés en memoria hasta que se cierra Quala. La caché de Google Cloud se cifra con una clave derivada de tu clave de API y se reutiliza entre sesiones con la misma clave. Los aciertos de caché no consumen cuota. Puedes eliminar todas las cachés con **Ajustes → General → Vaciar caché** sin reiniciar los contadores.

Los archivos `mymemory-usage.json`, `cloud-usage.json`, `gemini-usage.json`, `groq-usage.json`, `openrouter-usage.json` y `openai-usage.json` se guardan junto a los ajustes del usuario y la caché de Google Translate (`cloud-cache.bin`). Cada contador solo guarda el día o mes y el consumo acumulado. Evita borrarlos para conservar el consumo al reiniciar Quala.

## Versiones de prueba

Los paquetes incluyen .NET y los modelos. Las bibliotecas del escritorio y los permisos de captura dependen de cada sistema.

| Sistema | Paquete y uso | Integración |
| --- | --- | --- |
| Windows x64 | `Quala-3.23.0-win-x64.zip` → `Quala-3.23.0-win-x64/Quala.exe` | Atajos globales, captura GDI y bandeja del sistema. |
| Linux x64 | `tar -xzf Quala-3.23.0-linux-x64.tar.gz` y luego `./Quala-3.23.0-linux-x64/Quala` | Escritorio gráfico con X11 o XWayland, fontconfig y las [dependencias de Avalonia](https://docs.avaloniaui.net/docs/supported-platforms). |
| macOS con Apple Silicon | Extrae `Quala-3.23.0-osx-arm64.tar.gz`. Contiene `Quala.app`. | Versión de desarrollo sin firma de distribución ni notarización. macOS puede bloquearla. Requiere permiso para grabar la pantalla. |

**Linux.** En X11, Quala usa Xlib para capturar y X11-XCB para los atajos. Admite imágenes BGR de 32 bits. En una sesión Wayland se necesitan [slurp](https://github.com/emersion/slurp) y [grim](https://github.com/emersion/grim) y un compositor compatible. En ese caso asigna dos atajos del escritorio a la ruta completa de Quala con `--capture` y `--repeat`. El compositor controla la selección y la posición de las ventanas. El soporte de Wayland es parcial.

**macOS.** La captura usa la herramienta del sistema `screencapture`. Se crea una imagen temporal y se elimina al terminar de leerla. Los atajos usan Carbon. Puede ser necesario pulsar Fn para usar las teclas de función. Faltan pruebas en un Mac real. El paquete apunta a ARM64 por las bibliotecas nativas del motor ONNX incluidas en esta versión.

**Comandos.** Ejecutar Quala de nuevo muestra la ventana existente. `--capture` inicia una selección y `--repeat` repite la última del proceso actual. Si aún no hay una región, abre el selector. `--self-test` comprueba los modelos con la ilustración incluida, sin abrir el escritorio. Devuelve 0 si el resultado coincide.

## Arquitectura

Abre **Quala.slnx**. Los tres ejecutables usan la misma interfaz. Cada uno pasa su implementación de `DesktopPlatform` a `Launcher.Start`.

| Proyecto | Responsabilidad |
| --- | --- |
| Quala.Core | OCR, traductor integrado, clientes locales de Ollama y LM Studio, API externas por HTTPS, contadores, caché y preferencias. Independiente de Avalonia. |
| Quala.Desktop | Ventana principal, ajustes, selección, tarjeta de resultados, bandeja opcional y comunicación entre instancias. |
| Quala.Windows | Integración con Windows, captura, foco, registro de atajos y DPAPI. |
| Quala.Linux | Captura y atajos de X11, selección y captura mediante herramientas de Wayland. |
| Quala.MacOS | Captura, atajos de macOS y manifiesto de la aplicación. |
| Quala.Tests | Pruebas de OCR, traducción, coordenadas, cancelación, API simulada y vistas con Avalonia Headless. |
| tools/Quala.Benchmarks | Mediciones locales de rendimiento. Solo se incluye en las fuentes. |

La solución usa C#, .NET y Avalonia. No requiere Python, WPF ni Windows Forms.

### Flujo de una captura

1. [ProviderSession](Quala.Core/Settings/ProviderSession.cs) distingue el proveedor guardado, el que está disponible en la sesión y los cambios pendientes en Ajustes. Valida el formulario completo antes de guardar. Si falla la escritura, conserva las credenciales y el traductor activos. Cada solicitud usa un `TranslationTarget` inmutable con los datos de un solo proveedor.
2. [CaptureCoordinator](Quala.Desktop/Capture/CaptureCoordinator.cs) gestiona la selección, la repetición, la cancelación y la recuperación del foco. Descarta las imágenes que llegan después de cancelar o cambiar de proveedor. En las plataformas que usan el selector de Quala, cada pantalla conserva una sola imagen para la vista y el recorte. Solo la región seleccionada pasa a `ITextRecognizer`.
3. [Pipeline](Quala.Core/Translation/Pipeline.cs) coordina el trabajo de inferencia y dirige la traducción. [LocalInference](Quala.Core/Inference/LocalInference.cs) administra el OCR y la memoria del traductor ligero. El OCR se precarga al iniciar. El traductor solo se precarga cuando el usuario ha elegido el modo local.
4. [OnlineProvider](Quala.Core/Translation/OnlineProvider.cs) comprueba las pausas y reserva el consumo antes del envío. `CharacterProvider` cuenta caracteres de Google y MyMemory. `RequestProvider` cuenta solicitudes de IA. El panel lee el consumo en segundo plano. Cada archivo tiene su propio bloqueo y se descartan lecturas anteriores al último cambio de traductor o límite. Al agotar la cuota, `Pipeline` traduce toda la selección en el equipo. `ServerTranslator` gestiona Ollama y LM Studio por separado.
5. [ResultWindow](Quala.Desktop/Results/ResultWindow.axaml.cs) presenta el resultado y permite corregir el original mediante `ITextTranslator`. Los editores de proveedores usan `IProviderQueries` para consultar modelos y cuota. [ProfileSession](Quala.Desktop/Appearance/ProfileSession.cs) conserva la apariencia y la posición de cada perfil.

Los clientes HTTP están en [Quala.Core/Providers](Quala.Core/Providers). Al incorporar un servicio, conserva los identificadores numéricos existentes de `Engine`, define las condiciones y la unidad de consumo, y comprueba con respuestas simuladas el límite, la caché, la cancelación y el aislamiento de credenciales. Las pruebas de sesión se ejecutan sin abrir ventanas. Las pruebas de [interfaz](Quala.Tests/UI) comparten el entorno Avalonia Headless.

## Compilar y probar

Desde la raíz, usa PowerShell 7.4 o posterior y el SDK de .NET 10 indicado en [global.json](global.json). El script prefiere el SDK de `build/dotnet10` si existe. La primera compilación descarga los modelos, las insignias oficiales de Google Translate y las dependencias de NuGet. Se verifican los recursos por SHA-256 y se restauran las versiones de los archivos de bloqueo.

~~~powershell
./tools/build.ps1
./tools/build.ps1 -Target Windows -Offline -SkipArchive
~~~

Selecciona `Windows`, `Linux`, `MacOS` o `All` con `-Target`. Tras generar los paquetes y sus sumas SHA-256 en `dist/releases`, el script elimina la carpeta temporal de esa compilación. Con `-SkipArchive` conserva la aplicación sin comprimir en `build` y muestra su ruta.

La caché de NuGet se guarda en `build/packages` de forma predeterminada. Si en Windows MSBuild no encuentra una dependencia porque su ruta es demasiado larga, extrae las fuentes en un directorio corto o define una caché más corta con `$env:NUGET_PACKAGES = 'C:\nuget'` antes de compilar. Usa `-Offline` cuando los recursos y los paquetes ya estén disponibles en el equipo.

El ZIP de fuentes se genera sin depender de Git. Incluye los archivos que MSBuild selecciona para la solución, incluso clases, vistas y recursos en subcarpetas, junto con los scripts, las licencias y los archivos de bloqueo. Los modelos y las insignias se recuperan por separado con `tools/models.ps1`.

Para validar una publicación, ejecuta `./tools/test-packaging.ps1`. El script extrae el ZIP en una carpeta limpia, comprueba los archivos, restaura la solución y ejecuta las pruebas de ambas ediciones. También verifica que se incluyan los recursos anidados y se excluyan los datos locales. Admite `-Offline` y una comprobación rápida con `-InventoryOnly` que omite los modelos, la compilación y las pruebas de la aplicación.

La edición general es la predeterminada. El parámetro `-ProfessionalGemini` genera por separado la edición profesional. Úsala únicamente en entornos que cumplan los requisitos de Gemini, con acceso restringido a adultos y un proyecto de pago donde se requiera. Quala no verifica la edad, la región ni la facturación del proyecto. Es responsabilidad de quien despliega el cliente garantizar esos controles.

Con el SDK en el PATH también puedes desarrollar directamente con la CLI.

~~~powershell
./tools/models.ps1
dotnet restore Quala.slnx --locked-mode
dotnet build Quala.slnx -c Release --no-restore
dotnet test Quala.Tests -c Release --no-restore
dotnet run --project Quala.Windows -c Release --no-restore
~~~

Usa el proyecto correspondiente al sistema anfitrión para ejecutar la interfaz. La prueba opcional de la misión lee la ruta `QUALA_TEST_SCREENSHOT` y espera la captura original de *The DioField Chronicle* de 1271 × 982. La imagen del juego queda fuera de los paquetes. Las pruebas de texto sintético usan DejaVu Sans en Linux y Arial en Windows y macOS.

Las pruebas opcionales con servidores reales se activan asignando a `QUALA_TEST_OLLAMA_MODEL` o `QUALA_TEST_LM_STUDIO_MODEL` el identificador de un modelo instalado. Usan los puertos predeterminados, sin token, y una frase de prueba. Las demás pruebas de proveedores simulan las respuestas.

### Calidad continua

El proyecto activa las reglas recomendadas de .NET 10. Al ejecutar `./tools/test-packaging.ps1` se compilan ambas ediciones con las advertencias tratadas como errores, se ejecutan las pruebas de cada edición y se mide el rendimiento de la edición general. Usa `-Offline` con los modelos y la caché de paquetes ya preparados. La comprobación se realiza desde el ZIP de fuentes extraído en un directorio temporal.

En GitHub Actions, **Comprobar Quala** se ejecuta al subir cambios, al abrir o actualizar propuestas de cambios y mediante inicio manual. El flujo compara las fuentes con el índice de Git, prueba las dos ediciones y ejecuta el paquete extraído en su sistema y arquitectura. No requiere credenciales de traducción ni publica archivos.

### Validación nativa

Después de compilar, ejecuta `./tools/test-release.ps1` con el mismo `-Target` usado en la compilación. Comprueba las sumas, la arquitectura del ejecutable y de ONNX, las versiones y los documentos. Añade `-Native Window` para probar el motor, abrir brevemente la ventana y comprobar los atajos. Con `-Native Desktop` también captura la frase de la ilustración y la traduce. Estas pruebas usan preferencias temporales, sin cambiar los ajustes de una sesión abierta.

Windows y Linux X11 ejecutan la captura en la matriz automática. En Linux, una segunda prueba usa teclado y ratón en un servidor Xvfb privado. En macOS ARM64 el flujo evita solicitar permisos de pantalla. La prueba de captura en un Mac autorizado, la bandeja de Windows, Wayland y el escalado entre monitores forman parte del [recorrido de validación de la versión](RELEASE.md).

### Medir el rendimiento

Después de compilar en Release, ejecuta `./tools/test-performance.ps1` para comprobar el rendimiento con datos sintéticos. También puedes revisar la salida JSON del banco con `./tools/test-performance.ps1 -Report ./medicion.json`. Las comprobaciones exigen que las huellas coincidan entre lecturas equivalentes y que la latencia mediana con caché sea inferior a la mitad de la mediana sin caché. Los máximos de asignaciones administradas por operación son 24 MiB para la precarga, 256 KiB para el recorte y 1 MiB para la página. Dejan margen para las diferencias entre equipos. El tiempo absoluto y la memoria residente se informan por separado.

Tras compilar la solución en Release, ejecuta `dotnet run --project tools/Quala.Benchmarks -c Release --no-build`. Usa imágenes sintéticas y el traductor integrado. Añade `-- --game` para usar la captura de referencia de `QUALA_TEST_SCREENSHOT` en la prueba corta. La herramienta usa una ruta aislada para que vaciar la caché entre muestras no afecte a tus datos.

El informe JSON separa la carga de los modelos, la primera traducción, el OCR con cambios de píxeles, la repetición idéntica, la traducción con el modelo cargado y la consulta en caché. Compara varias ejecuciones en procesos nuevos y con una carga del equipo similar. `Output` contiene una huella para verificar que el texto coincide. `MedianMs` mide latencia y `MeanCpuMs` suma el trabajo de los núcleos. `AllocatedKiB` mide asignaciones administradas por operación. `WorkingMiB` y `PeakMiB` miden memoria residente del proceso de prueba, sin la interfaz ni el juego.

Para medir capturas consecutivas con Avalonia Headless, ejecuta estas pruebas por separado en PowerShell tras compilar en Release. Solo usan imágenes sintéticas o la ilustración de práctica. El primer ensayo abre y cancela 50 veces el selector de dos pantallas de 3840 × 2160. El segundo intercala 50 cancelaciones con 50 lecturas y traducciones locales, alternando selección nueva y repetición. Las variables solo activan las mediciones ampliadas en el proceso de pruebas.

~~~powershell
try {
    $env:QUALA_TEST_DUAL_4K = "1"
    dotnet test Quala.Tests -c Release --no-build --filter "FullyQualifiedName~DualMonitorSelections" --logger "console;verbosity=detailed"
    $env:QUALA_TEST_CAPTURE_SERIES = "1"
    dotnet test Quala.Tests -c Release --no-build --filter "FullyQualifiedName~FreshAndRepeatedRegions" --logger "console;verbosity=detailed"
} finally {
    Remove-Item Env:QUALA_TEST_DUAL_4K, Env:QUALA_TEST_CAPTURE_SERIES -ErrorAction SilentlyContinue
}
~~~

Las líneas `Dual4K` y `Series` incluyen muestras de tiempo en milisegundos y memoria residente en bytes. La serie completa mide hasta que se muestra la traducción, incluida la primera carga. Para ampliar un ensayo a 500 ciclos, asigna `"500"` a su variable. Estas simulaciones permiten comprobar la lógica de selección y cancelación sin capturar el escritorio. Para evaluar el tiempo del controlador gráfico o el escalado del sistema hay que probar con monitores físicos.

## Licencia y distribución

Para generar el MSIX y el ZIP de Windows juntos desde PowerShell 7.4 o posterior en Windows x64, usa `./tools/build.ps1 -Target Windows -MicrosoftStore`. Consulta [las pruebas de publicación](RELEASE.md) y [la ficha para Partner Center](STORE.md).

Copyright © 2026 Quala contributors. SPDX-License-Identifier: `GPL-3.0-or-later`.

Quala es software libre. Puedes redistribuirlo y modificarlo bajo la [Licencia Pública General de GNU](LICENSE), versión 3 o, a tu elección, cualquier versión posterior publicada por la Free Software Foundation. Se entrega sin garantía, incluso sin garantía implícita de comerciabilidad o idoneidad para un propósito particular. Los modelos, bibliotecas y marcas mantienen sus propias condiciones. Consulta los [créditos](CREDITOS.md) y los [avisos de terceros](THIRD_PARTY_NOTICES.md).

Para preparar una publicación, ejecuta las pruebas y `./tools/build.ps1` desde la misma revisión. Publica juntos los archivos de `dist/releases/3.23.0/` en la versión de GitHub correspondiente, incluido **Quala-3.23.0-source.zip** con el código fuente, los scripts de compilación y los archivos de bloqueo. Ofrece ese código sin coste junto a los binarios mientras los distribuyas. Separa los paquetes profesionales y conserva los avisos de terceros. Comprueba las sumas con `Get-FileHash` o `sha256sum -c SHA256-All.txt`.
