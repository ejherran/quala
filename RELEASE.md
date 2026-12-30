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

## Publicación manual en GitHub

En la revisión validada, prepara una etiqueta con la versión y un borrador que identifique cambios, sistemas verificados y limitaciones. Para una compilación completa adjunta los tres paquetes, el ZIP de fuentes de la misma revisión y `SHA256-All.txt`. Verifica las descargas y conserva los avisos y las fuentes disponibles junto a los binarios. Si se modifica algún archivo después de calcular las sumas, vuelve a generar y comprobar el conjunto.
