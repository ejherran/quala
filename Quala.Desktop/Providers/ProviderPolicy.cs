// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Media.Imaging;
using Quala.Core;

namespace Quala.Desktop;

public static class ProviderPolicy
{
    // A general audience distribution must not turn on Gemini on a shared PC
    // (including by restoring preferences from an earlier or professional build).
#if PROFESSIONAL_GEMINI
    public static bool ProfessionalGemini => true;
#else
    public static bool ProfessionalGemini => false;
#endif

    public static Uri Terms(this Engine mode) => new(mode switch
    {
        Engine.GoogleCloud => "https://cloud.google.com/terms/service-terms",
        Engine.MyMemory => "https://mymemory.translated.net/terms-and-conditions",
        Engine.Gemini => "https://ai.google.dev/gemini-api/terms",
        Engine.Groq => "https://console.groq.com/docs/legal/services-agreement",
        Engine.OpenRouter => "https://openrouter.ai/terms",
        Engine.OpenAI => "https://openai.com/policies/services-agreement/",
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    });

    public static string Confirmation(this Engine mode) => mode switch
    {
        Engine.Gemini => "Soy mayor de edad (18+). Confirmo uso profesional en una región admitida, sin acceso de menores y con plan de pago donde se exige.",
        Engine.Groq or Engine.OpenRouter => "Tengo al menos 18 años y acepto las condiciones del servicio y del modelo.",
        Engine.OpenAI => "Acepto las condiciones de OpenAI y el coste de la API. Cuento con permiso de mi tutor si soy menor.",
        _ => "Acepto las condiciones del servicio y el envío del texto seleccionado."
    };

    static readonly Lazy<Bitmap?> badge = Badge("google-translate.png",
        "1FDFD41D1528F726E6A3198DFAF49C2BE19F770D4E3DA9ED83BB8C50652602FC");
    static readonly Lazy<Bitmap?> color = Badge("google-color-short.png",
        "E6EA592AA05BB4AF335B1E42B91BB20586B39B9BDEF512BB5F0A10F0FF864C63");
    static readonly Lazy<Bitmap?> white = Badge("google-white-short.png",
        "82C2B7AD57DE43DE1D37CDDF80BB74D8518A40B5609636839693F465C6570E5B");

    static Lazy<Bitmap?> Badge(string file, string hash) => new(() =>
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Branding", file);
            byte[] bytes = File.ReadAllBytes(path);
            if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)) != hash) return null;
            return new Bitmap(new MemoryStream(bytes));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    });
    public static Bitmap? GoogleBadge => badge.Value;
    public static Bitmap? GoogleResultBadge(bool light) => light ? color.Value : white.Value;

    public static string? Unavailable(this Engine mode) => mode switch
    {
        Engine.Gemini when !ProfessionalGemini => "Gemini se reserva para la edición profesional de acceso restringido.",
        Engine.GoogleCloud when GoogleBadge == null || color.Value == null || white.Value == null =>
            "Falta la insignia de Google Translate. Vuelve a extraer el paquete completo.",
        _ => null
    };
}
