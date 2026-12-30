# Componentes y servicios de terceros

La licencia [GPL-3.0-or-later](LICENSE) cubre el código de Quala, incluidos sus clientes HTTP, y los recursos propios. Cada componente externo conserva sus avisos y condiciones. Las dependencias exactas se indican en los archivos `packages.lock.json` y el script `tools/models.ps1` verifica los recursos por SHA-256. La distribución contiene las licencias y avisos de los paquetes en `licenses/`.

## Modelos locales

- **PP-OCRv5 mobile**. PaddlePaddle, [detector](https://huggingface.co/PaddlePaddle/PP-OCRv5_mobile_det) y [lector inglés](https://huggingface.co/PaddlePaddle/en_PP-OCRv5_mobile_rec). [Exportación de RapidOCR distribuida por reyrodrigues](https://huggingface.co/reyrodrigues/PP-OCRv5-Mobile-EN-ONNX/tree/2e5985d6d1bed5ba6386deb0dbef315dba4a4395). Ambos archivos ONNX se distribuyen sin cambios bajo [Apache 2.0](licenses/Apache-2.0.txt).
- **OPUS-MT inglés a español**. Grupo de Tecnología del Lenguaje de la Universidad de Helsinki, Helsinki-NLP. Jörg Tiedemann y Santhosh Thottingal, 2020. [OPUS-MT – Building open translation services for the World](https://aclanthology.org/2020.eamt-1.61/). EAMT 2020. La [ficha de origen](https://huggingface.co/Helsinki-NLP/opus-mt-en-es) indica [Apache 2.0](licenses/Apache-2.0.txt) y el [proyecto OPUS-MT](https://github.com/Helsinki-NLP/Opus-MT) señala [CC BY 4.0](licenses/CC-BY-4.0.txt) para los modelos públicos. Se conservan ambos avisos y la atribución.
- **Conversión de OPUS-MT**. Xenova convirtió el modelo a ONNX y cuantizó los pesos. Quala incluye sin cambios los dos pesos cuantizados, `source.spm`, `vocab.json` y `config.json` de la [revisión 4b002a4](https://huggingface.co/Xenova/opus-mt-en-es/tree/4b002a4c7edd54a7ced58877258b87f7efd3f892). Esa ficha remite al original sin especificar una licencia adicional. [jmlweb](https://huggingface.co/jmlweb/opus-mt-en-es/tree/35c013ef80c53e19ab856a3040ef646e88fdcf09) documenta la misma conversión de los pesos bajo [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Su tokenizador modificado queda fuera de Quala.

## Plataforma y bibliotecas de ejecución

| Componente | Licencia principal y procedencia |
| --- | --- |
| .NET 10, System.Numerics.Tensors y System.Security.Cryptography.ProtectedData | [MIT, .NET Foundation y Microsoft](https://github.com/dotnet/runtime) |
| Avalonia 12.2.2, Desktop, Fluent y adaptadores de plataforma | [MIT, AvaloniaUI](https://github.com/AvaloniaUI/Avalonia) |
| MicroCom.Runtime y Tmds.DBus.Protocol | [MIT, Nikita Tsukanov y Tom Deseyn](licenses/Avalonia-MicroCom-Tmds-MIT.txt) |
| ANGLE para Windows | [BSD de tres cláusulas, autores de ANGLE](https://chromium.googlesource.com/angle/angle/+/main/LICENSE) |
| Inter de Rasmus Andersson y colaboradores | [SIL Open Font License 1.1](licenses/Inter-OFL.txt) |
| SkiaSharp 3.119.4 y HarfBuzzSharp 8.3.1.3 | [MIT, Xamarin y Microsoft](https://github.com/mono/SkiaSharp). Las bibliotecas nativas tienen avisos adicionales. |
| ONNX Runtime 1.24.4 y su interfaz .NET | [MIT, Microsoft](https://github.com/microsoft/onnxruntime/tree/v1.24.4) |
| ML.Tokenizers 2.0.1 | [MIT, .NET Foundation](https://github.com/dotnet/machinelearning) |
| Google.Protobuf 3.30.2 | [BSD de tres cláusulas, Google](licenses/Google.Protobuf.txt) |

Los textos de terceros incluidos por NuGet pueden enumerar componentes opcionales o de otras plataformas. Para identificar los binarios de un paquete consulta también `Quala.deps.json`. Las herramientas de prueba xUnit, Microsoft.NET.Test.Sdk y Avalonia Headless no se distribuyen con la aplicación. Las herramientas de captura del sistema, X11, grim y slurp se usan desde la instalación del usuario.

## Servicios opcionales

Quala se comunica con instalaciones independientes de [Ollama](https://docs.ollama.com/api/introduction) y [LM Studio](https://lmstudio.ai/docs/developer) por HTTP en el equipo del usuario. Estos servidores y los modelos elegidos en ellos se obtienen por separado y están sujetos a sus propias licencias. El traductor integrado de Quala funciona sin instalar esos programas.

Cada usuario debe tener permiso para usar el servicio y enviar el contenido. Los nombres y marcas pertenecen a sus titulares. Estos servicios son independientes del proyecto y sus condiciones se aplican al uso de las API.

| Servicio | Condiciones y referencias |
| --- | --- |
| MyMemory | [Condiciones de Translated](https://mymemory.translated.net/terms-and-conditions) y [cuotas](https://mymemory.translated.net/doc/usagelimits.php). Una consulta por fragmento, sin reventa ni evasión de límites. |
| Google Translate | [Cloud Translation API](https://cloud.google.com/translate), [condiciones](https://cloud.google.com/terms/service-terms) y [atribución](https://docs.cloud.google.com/translate/attribution). Las insignias oficiales se distribuyen sin modificar en `Branding/`. La ventana principal usa `google-translate.png` y el resultado usa `google-color-short.png` o `google-white-short.png` según el fondo. La marca y las insignias de Google quedan fuera de la GPL. |
| Gemini | [Condiciones adicionales](https://ai.google.dev/gemini-api/terms), [condiciones de las API de Google](https://developers.google.com/terms) y [regiones admitidas](https://ai.google.dev/gemini-api/docs/available-regions). Solo en la compilación profesional restringida. |
| Groq | [Acuerdo de servicio](https://console.groq.com/docs/legal/services-agreement), [GPT-OSS 20B](https://huggingface.co/openai/gpt-oss-20b). |
| OpenRouter | [Condiciones de OpenRouter](https://openrouter.ai/terms) y [Gemma 4 26B](https://huggingface.co/google/gemma-4-26B-A4B-it). Solo se solicita la variante gratuita. |
| OpenAI | [Acuerdo de servicios](https://openai.com/policies/services-agreement/), [políticas de uso](https://openai.com/policies/usage-policies/) y [tarifas](https://developers.openai.com/api/docs/pricing/). |

Si redistribuyes Quala, conserva los avisos y facilita el código fuente correspondiente con sus instrucciones de compilación. Los archivos de cada versión se identifican en el [README](README.md).
