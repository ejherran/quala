# Colaborar en Quala

Para informar de un fallo, indica la versión que aparece en Inicio, sistema, arquitectura, pasos y resultado esperado. Prueba con la frase de la ventana principal y elimina los datos personales. Consulta la [política de seguridad](SECURITY.md) para problemas sensibles.

## Preparar un cambio

1. Sigue la [guía de compilación](README.md#compilar-y-probar). Usa la versión del SDK indicada en `global.json`, PowerShell 7.4 o posterior y las dependencias bloqueadas.
2. Incluye una prueba que reproduzca el problema. Mantén las reglas de traducción en `Quala.Core`, las vistas compartidas en `Quala.Desktop` y las llamadas al sistema en su adaptador.
3. Usa carpetas temporales y proveedores simulados en las pruebas. El flujo de GitHub funciona sin claves personales. Las pruebas con modelos de servidores locales y la captura externa de referencia son opcionales.
4. Ejecuta `./tools/test-packaging.ps1`. Con modelos y dependencias ya disponibles puedes añadir `-Offline`. Si agregas scripts o documentación fuera de los proyectos, revisa `Get-QualaSourceInputs` en `tools/packaging.ps1`.
5. Revisa `git diff --cached` y ejecuta `./tools/test-packaging.ps1 -Offline -InventoryOnly -CheckIndex` para comparar las fuentes con el índice. Describe los sistemas probados en la propuesta de cambios.

Las contribuciones al código de Quala se distribuyen bajo [GPL-3.0-or-later](LICENSE). Documenta la procedencia y licencia de cualquier recurso nuevo. Mantén los modelos descargados, capturas y datos de usuario fuera del repositorio.
