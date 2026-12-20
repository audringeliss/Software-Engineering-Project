using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GuessWho.Server.Models;

public sealed record CreateRoomRequest
{
    [Required, StringLength(40, MinimumLength = 1)]
    [JsonPropertyName("playerName")]
    public required string PlayerName { get; init; }

    [Range(2, 4)]
    [JsonPropertyName("maxPlayers")]
    public int MaxPlayers { get; init; } = 2;

    [StringLength(32)]
    [JsonPropertyName("gameMode")]
    public string GameMode { get; init; } = "EveryoneVsEveryone";
}

public sealed record StartRoomRequest
{
    [Required]
    [JsonPropertyName("playerId")]
    public required string PlayerId { get; init; }
}

public sealed record SwitchTeamRequest
{
    [Required]
    [JsonPropertyName("playerId")]
    public required string PlayerId { get; init; }
}

public sealed record JoinRoomRequest
{
    [JsonPropertyName("code")]
    public string Code { get; init; } = string.Empty;

    [JsonPropertyName("roomCode")]
    public string RoomCode
    {
        get => Code;
        init => Code = value;
    }

    [Required, StringLength(40, MinimumLength = 1)]
    [JsonPropertyName("playerName")]
    public required string PlayerName { get; init; }
}

public sealed record ProposeCategoryRequest
{
    [Required]
    [JsonPropertyName("playerId")]
    public required string PlayerId { get; init; }

    [Required]
    [JsonPropertyName("category")]
    public required string Category { get; init; }

    [JsonPropertyName("boardSize")]
    public int? BoardSize { get; init; }
}

public sealed record RespondCategoryRequest
{
    [Required]
    [JsonPropertyName("playerId")]
    public required string PlayerId { get; init; }

    [JsonPropertyName("accept")]
    public required bool Accept { get; init; }
}

public sealed record SelectTargetRequest
{
    [Required]
    [JsonPropertyName("playerId")]
    public required string PlayerId { get; init; }

    [JsonPropertyName("category")]
    public string Category { get; init; } = string.Empty;

    [Required]
    [JsonPropertyName("targetId")]
    public required string TargetId { get; init; }
}

public sealed record AskRoomQuestionRequest
{
    [Required]
    [JsonPropertyName("playerId")]
    public required string PlayerId { get; init; }

    [Required, StringLength(200, MinimumLength = 1)]
    [JsonPropertyName("questionText")]
    public required string QuestionText { get; init; }

    [JsonPropertyName("targetPlayerId")]
    public string? TargetPlayerId { get; set; }
}

public sealed record AnswerRoomQuestionRequest
{
    [Required]
    [JsonPropertyName("playerId")]
    public required string PlayerId { get; init; }

    [JsonPropertyName("isTrue")]
    public required bool IsTrue { get; init; }
}

public sealed record FlipRoomCardRequest
{
    [Required]
    [JsonPropertyName("playerId")]
    public required string PlayerId { get; init; }

    [Required]
    [JsonPropertyName("cardId")]
    public required string CardId { get; init; }
}

public sealed record GuessRoomCardRequest
{
    [Required]
    [JsonPropertyName("playerId")]
    public required string PlayerId { get; init; }

    [Required]
    [JsonPropertyName("cardId")]
    public required string CardId { get; init; }

    [JsonPropertyName("targetPlayerId")]
    public string? TargetPlayerId { get; set; }
}

public sealed record SendRoomChatRequest
{
    [Required]
    [JsonPropertyName("playerId")]
    public required string PlayerId { get; init; }

    [Required, StringLength(500, MinimumLength = 1)]
    [JsonPropertyName("text")]
    public required string Text { get; init; }

    [JsonPropertyName("scope")]
    public string Scope { get; init; } = "all";
}

public sealed record RematchRequest
{
    [Required]
    [JsonPropertyName("playerId")]
    public required string PlayerId { get; init; }
}
