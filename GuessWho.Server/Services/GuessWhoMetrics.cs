using System.Diagnostics.Metrics;

namespace GuessWho.Server.Services;

public sealed class GuessWhoMetrics
{
    public const string MeterName = "GuessWho.Server";

    public GuessWhoMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);

        RoomsCreated = meter.CreateCounter<long>(
            "guesswho.rooms.created",
            description: "Total number of game rooms created");

        GuessesSubmitted = meter.CreateCounter<long>(
            "guesswho.guesses.submitted",
            description: "Total number of guesses submitted");

        TurnDurationMs = meter.CreateHistogram<double>(
            "guesswho.turn.duration.ms",
            unit: "ms",
            description: "Duration of turns in milliseconds");
    }

    public Counter<long> RoomsCreated { get; }
    public Counter<long> GuessesSubmitted { get; }
    public Histogram<double> TurnDurationMs { get; }
}
