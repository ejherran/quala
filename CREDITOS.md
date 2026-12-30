# Créditos de Quala

- La interfaz usa [Avalonia](https://github.com/AvaloniaUI/Avalonia), Fluent y la fuente [Inter](https://github.com/rsms/inter). SkiaSharp y HarfBuzzSharp gestionan gráficos y tipografía.
- El reconocimiento usa el detector móvil y el lector inglés de [PaddleOCR PP-OCRv5](https://huggingface.co/PaddlePaddle/en_PP-OCRv5_mobile_rec), en [formato ONNX](https://huggingface.co/reyrodrigues/PP-OCRv5-Mobile-EN-ONNX).
- La traducción local usa [OPUS-MT inglés-español de Helsinki-NLP](https://huggingface.co/Helsinki-NLP/opus-mt-en-es) de la Universidad de Helsinki y la [conversión ONNX cuantizada de Xenova](https://huggingface.co/Xenova/opus-mt-en-es). Jörg Tiedemann y Santhosh Thottingal, 2020. [OPUS-MT – Building open translation services for the World](https://aclanthology.org/2020.eamt-1.61/). EAMT 2020.
- La ejecución utiliza .NET, [ONNX Runtime](https://onnxruntime.ai/), Microsoft.ML.Tokenizers y Google.Protobuf.
- Los clientes opcionales de Quala acceden por HTTPS a MyMemory de Translated, Google Translate mediante [Cloud Translation API](https://cloud.google.com/translate), Gemini, Groq, OpenRouter y OpenAI. Los modelos de IA se ejecutan en los servicios elegidos.
- El logotipo de Quala y la ilustración de práctica forman parte del proyecto. La insignia de Google Translate pertenece a Google y se utiliza para identificar sus resultados.

Consulta los [avisos de terceros](THIRD_PARTY_NOTICES.md), las [licencias](licenses/) y la [política de privacidad](PRIVACY.md).
