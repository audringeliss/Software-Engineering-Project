namespace GuessWho.Server.Services;

public sealed record TimedOutTurn(string TimedOutRole, string CurrentTurnRole, DateTime TurnDeadlineAt);
