// SPDX-License-Identifier: GPL-3.0-or-later

namespace Quala.Core;

public enum TranslationFailure { Provider, Protocol, Timeout, Connection, LocalModel, UnknownOutcome }

// Only the provider adapters create messages safe for display. Never forward
// arbitrary exception messages from HTTP handlers or response parsers.
public class ProviderException : InvalidOperationException
{
    internal ProviderException(string message, TranslationFailure failure = TranslationFailure.Provider)
        : base(message) => Failure = failure;

    public TranslationFailure Failure { get; }
}

internal static class ProviderHttp
{
    internal static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(12) };

    internal class Rejected(string message) : ProviderException(message);

    // A timeout or failed upstream response does not confirm a rejection.
    // Only Rejected allows OnlineProvider to roll back the durable reservation.
    internal static void ThrowIfOutcomeUnknown(int status)
    {
        if (status is 408 or 500 or 502 or 504)
            throw new ProviderException("El servicio no confirmó el resultado. Se conserva la reserva de consumo por precaución.",
                TranslationFailure.UnknownOutcome);
    }

    internal sealed class QuotaExceeded(HttpResponseMessage response, TimeSpan retry, string? reason = null,
        DateTimeOffset? reset = null, bool nextUtcDay = false) : Rejected("Cuota agotada.")
    {
        public string? Reason { get; } = reason;
        readonly TimeSpan? delay = response.Headers.RetryAfter?.Delta;
        readonly DateTimeOffset? date = response.Headers.RetryAfter?.Date;
        public DateTimeOffset RetryAt(DateTimeOffset now)
        {
            if (date > now) return date.Value;
            if (delay > TimeSpan.Zero) return now + delay.Value;
            if (reset > now) return reset.Value;
            if (nextUtcDay) return new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero);
            return now + retry;
        }
    }
}
