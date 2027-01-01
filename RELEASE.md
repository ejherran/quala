# Verificación de una versión de Quala

## Antes de subir el código

- Comprueba el número de versión en `Directory.Build.props`, el manifiesto de Windows, `Info.plist`, el README y la política de privacidad.
- Revisa el índice con `git diff --cached --check` y `git diff --cached`. Excluye credenciales, rutas privadas, modelos, configuraciones, capturas y paquetes. En una copia limpia, ejecuta los controles desde la misma revisión que se va a distribuir.
- Configura el canal privado para informes de seguridad en GitHub y comprueba la guía [SECURITY.md](SECURITY.md). El flujo de validación tiene permisos de lectura y no publica versiones.

## Construir y verificar

```powershell
./tools/test-packaging.ps1 -CheckIndex
./tools/build.ps1 -Offline
./tools/test-release.ps1
```

El primer paso compara el inventario con Git y ejecuta las pruebas de las dos ediciones desde el ZIP limpio. El segundo genera la edición general. El tercero comprueba las sumas del conjunto, extrae los binarios y verifica arquitectura, versiones y documentos. Usa el mismo `-Target` para construir y verificar una sola plataforma. Para la edición profesional, añade `-ProfessionalGemini` en los dos últimos pasos y mantén los paquetes separados.

## Ejecutar el paquete en su sistema

Usa únicamente paquetes de procedencia conocida. Las sumas detectan cambios en los archivos y no acreditan su origen. Ejecuta el comando de tu plataforma después de compilar con `-Target All` o añade el mismo `-Target` que usaste al compilar.

| Entorno | Comando en PowerShell | Cobertura |
| --- | --- | --- |
| Windows x64 | `./tools/test-release.ps1 -Native Desktop` | Ventana, atajo, protección de un valor ficticio con DPAPI, captura GDI, OCR, traducción local y cierre |
| Linux x64 con X11 | `./tools/test-release.ps1 -Native Desktop -X11` | Captura X11 y recorrido de teclado y ratón en Xvfb, con xauth, xwininfo, xmodmap y xdotool |
| macOS ARM64 | `./tools/test-release.ps1 -Native Window` | Paquete de Apple Silicon, motor local, ventana, registro de atajos y cierre sin pedir grabación de pantalla |

El control de escritorio abre brevemente Quala con preferencias temporales. Deja visible la frase de práctica. Si otra aplicación ocupa los atajos, revisa el resultado antes de repetir. Los comandos equivalentes del ejecutable son `--self-test` para el motor integrado, `--test-window` para abrir la ventana y `--test-desktop` para leer la frase desde pantalla y traducirla. La prueba de ventana no realiza capturas. Al ejecutar directamente el binario comprueba el código de salida y el indicador `QUALA_NATIVE_OK` en las dos pruebas de ventana.

La matriz de GitHub Actions en `.github/workflows/check.yml` ejecuta los controles automáticos por plataforma. En Linux inicia una pantalla virtual también para la primera captura. En un Mac con permiso de grabación, completa la validación con `-Native Desktop`. Registra sistema, arquitectura, revisión, escala y resultado de cada comprobación. Marca lo que no se pudo ejecutar como pendiente.

## Recorrido manual en escritorios reales

- [ ] Abrir el paquete extraído. Verificar versión y traductor local. Usar F7 y arrastrar alrededor de la frase de práctica. Debe aparecer «Encuentra la llave del castillo.»
- [ ] Cerrar con Esc, repetir con Mayús + F7, cancelar una selección y capturar de nuevo. Probar un atajo ocupado y cerrar el programa. Confirmar que otra instancia puede registrar la tecla liberada.
- [ ] Comprobar tarjeta y subtítulos con escala fraccionaria, dos monitores y selección en el secundario. Revisar foco, bordes y desplazamiento.
- [ ] En Windows, minimizar a la bandeja, abrir desde el icono y salir desde su menú.
- [ ] En macOS, probar el inicio desde Finder, el permiso de pantalla denegado y concedido, Fn y Retina. Identificar expresamente la falta de firma de distribución y notarización cuando corresponda.
- [ ] En Wayland compatible, probar `slurp` y `grim`, la cancelación, los atajos externos `--capture` y `--repeat` y el comportamiento sin esas herramientas. Xvfb solo cubre X11.

## Preparar Microsoft Store y GitHub desde la misma revisión

En Windows x64, usa PowerShell 7.4 o posterior y el SDK de .NET que indica `global.json`. Desde la raíz, ejecuta estos comandos para la edición general.

```powershell
./tools/test-packaging.ps1 -CheckIndex
./tools/build.ps1 -MicrosoftStore
./tools/test-release.ps1 -Native Desktop
```

El segundo comando genera los paquetes portátiles para los tres sistemas, el código fuente y el MSIX para PC x64. Añade `-Target Windows` a los dos últimos comandos si solo preparas Windows. La primera compilación de Store obtiene Microsoft.Windows.SDK.BuildTools de NuGet en `build/` y comprueba su SHA-256 antes de extraerlo. Después puedes usar `-Offline` con las dependencias en caché.

Los archivos para la tienda quedan en `dist/store/<versión>/`. El MSIX va en Paquetes y el contenido de `listing/` sirve para la ficha de [Partner Center](STORE.md). MakeAppx comprueba el manifiesto, empaqueta y descomprime la aplicación. El script compara los archivos extraídos con los de la compilación, ejecuta las pruebas de la edición Store y genera capturas de la interfaz en un escritorio virtual, con los datos de práctica. La automatización no publica ni instala software. Microsoft firma el MSIX para la distribución en su tienda.

### Validación adicional de la edición instalada

La comprobación del archivo y las pruebas sobre el ZIP no cubren la ejecución bajo identidad de paquete. Usa una máquina de prueba y una copia firmada para desarrollo con el mismo editor, o un paquete distribuido mediante un grupo privado de la tienda. Conserva intacto el MSIX para Partner Center y mantén las claves de firma fuera del repositorio.

- [ ] Instalar en un perfil limpio, abrir desde Inicio y completar el recorrido de Windows anterior sin conexión. Probar también con teclado y lector de pantalla.
- [ ] Confirmar que en General solo aparece el aviso de Microsoft Store y que en Acerca de funciona el enlace a GitHub Issues.
- [ ] Crear un perfil y reiniciar. Comprobar que los cambios persisten, que no se importan autorizaciones del ZIP y que, al salir de una edición, la otra recupera F7.
- [ ] Comprobar que los datos persisten al actualizar. Desinstalar y revisar que la carpeta de la edición portátil sigue intacta.
- [ ] Ejecutar Windows App Certification Kit sobre la edición instalada y guardar su informe. Revisar los resultados antes de enviar.
- [ ] Confirmar los enlaces públicos de privacidad, código fuente y soporte, y revisar la disponibilidad, las licencias y las declaraciones de [STORE.md](STORE.md).

## Publicación manual en GitHub

En la revisión validada, prepara una etiqueta con la versión y un borrador que identifique cambios, sistemas verificados y limitaciones. Para una compilación completa adjunta los tres paquetes, el ZIP de fuentes de la misma revisión y `SHA256-All.txt`. Verifica las descargas y conserva los avisos y las fuentes disponibles junto a los binarios. Si se modifica algún archivo después de calcular las sumas, vuelve a generar y comprobar el conjunto.
