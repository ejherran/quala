// SPDX-License-Identifier: GPL-3.0-or-later
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Quala.Desktop;

internal enum Stage { Preload, Capture, Ocr, Translation, Model, Provider, Network, Protocol, Usage, Storage, Display, Native, Shutdown }
internal enum Outcome { Ok, Failed, Cancelled, Empty, Timeout, Rejected, Unconfirmed, Limit, Cache }

// Session only. Keep the input schema closed: no exception, URL, path, free
// text, credential, image, model name, account ID or wall-clock timestamp.
internal sealed class SessionDiagnostics
{
    const int Capacity = 64;
    readonly Queue<(Stage Stage, Outcome Outcome, long? Milliseconds)> events = new(Capacity);
    internal bool HasFailures => Snapshot().Any(e => e.Item2 == Outcome.Failed);

    public void Record(Stage stage, Outcome outcome = Outcome.Failed, long? started = null)
    {
        long? duration = started.HasValue ? (long)Stopwatch.GetElapsedTime(started.Value).TotalMilliseconds : null;
        lock (events)
        {
            if (events.Count == Capacity) events.Dequeue();
            events.Enqueue((stage, outcome, duration));
        }
    }

    public string Report()
    {
        var report = new StringBuilder().Append("Quala ").AppendLine(typeof(SessionDiagnostics).Assembly.GetName().Version!.ToString(3));
        var snapshot = Snapshot();
        if (snapshot.Length == 0) return report.Append("Sin eventos en esta sesión.").ToString();
        foreach (var (stage, outcome, ms) in snapshot.Reverse())
        {
            report.Append(stage switch
            {
                Stage.Preload => "Precarga", Stage.Capture => "Captura", Stage.Ocr => "OCR",
                Stage.Translation => "Traducción", Stage.Model => "Modelo local", Stage.Provider => "Proveedor",
                Stage.Network => "Conexión", Stage.Protocol => "Respuesta", Stage.Usage => "Consumo",
                Stage.Storage => "Almacenamiento", Stage.Display => "Presentación", Stage.Native => "Sistema",
                Stage.Shutdown => "Cierre", _ => "Otro"
            }).Append(" · ").Append(outcome switch
            {
                Outcome.Ok => "Correcto", Outcome.Cancelled => "Cancelado", Outcome.Empty => "Sin texto",
                Outcome.Timeout => "Tiempo agotado", Outcome.Rejected => "Rechazado", Outcome.Unconfirmed => "Sin confirmar",
                Outcome.Limit => "Límite", Outcome.Cache => "Caché", _ => "Error"
            });
            if (ms.HasValue) report.Append(" · ").Append(ms.Value.ToString(CultureInfo.InvariantCulture)).Append(" ms");
            report.AppendLine();
        }
        return report.ToString();
    }

    (Stage, Outcome, long?)[] Snapshot()
    {
        lock (events) return events.ToArray();
    }
}
