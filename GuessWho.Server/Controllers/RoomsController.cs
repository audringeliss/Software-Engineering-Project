using System.Security.Claims;
using GuessWho.Server.Exceptions;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace GuessWho.Server.Controllers;

[ApiController]
[Route("api/rooms")]
public class RoomsController : ControllerBase
{
    private readonly IGameRoomStore _roomStore;
    private readonly IRoomActionExecutor<GameRoom> _executor;
    private readonly RoomGameplayService _gameplay;
    private readonly IGameTurnNotifier _turnNotifier;
    private readonly IRoomStateBuilder _stateBuilder;
    private readonly GuessWhoMetrics _metrics;
    private readonly ILogger<RoomsController> _logger;

    public RoomsController(
        IGameRoomStore roomStore,
        IRoomActionExecutor<GameRoom> executor,
        RoomGameplayService gameplay,
        IGameTurnNotifier turnNotifier,
        IRoomStateBuilder stateBuilder,
        GuessWhoMetrics metrics,
        ILogger<RoomsController> logger)
    {
        _roomStore = roomStore;
        _executor = executor;
        _gameplay = gameplay;
        _turnNotifier = turnNotifier;
        _stateBuilder = stateBuilder;
        _metrics = metrics;
        _logger = logger;
    }

    [HttpPost]
    public IActionResult CreateRoom([FromBody] CreateRoomRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.PlayerName))
        {
            return BadRequest("Player name is required.");
        }

        var room = _roomStore.Create(
            request.PlayerName,
            request.MaxPlayers,
            request.GameMode,
            GetAuthenticatedUserId());
        var role = GameRoomStore.GetRole(room, room.CreatorId);

        _metrics.RoomsCreated.Add(1, new KeyValuePair<string, object?>("mode", room.GameMode));
        _logger.LogInformation("Created room {RoomCode} in mode {GameMode}", room.Code, room.GameMode);

        return Ok(new RoomMembershipResponse(room.Code, room.CreatorId, role ?? string.Empty));
    }

    [HttpPost("join")]
    [HttpPost("{code}/join")]
    public IActionResult JoinRoom(string? code, [FromBody] JoinRoomRequest request)
    {
        var targetCode = !string.IsNullOrWhiteSpace(code)
            ? code
            : (!string.IsNullOrWhiteSpace(request.Code) ? request.Code : request.RoomCode);

        if (string.IsNullOrWhiteSpace(targetCode))
        {
            throw new RoomNotFoundException(string.Empty);
        }

        _ = _roomStore.Find(targetCode)
            ?? throw new RoomNotFoundException(targetCode);

        string? joinerId = null;

        var room = _roomStore.ExecuteAtomic(targetCode, baseRoom =>
        {
            joinerId = _roomStore.Join(baseRoom, request.PlayerName, GetAuthenticatedUserId());
            return joinerId == null ? null : baseRoom;
        });

        if (room == null || joinerId == null)
        {
            throw new RoomFullException(targetCode);
        }

        var role = GameRoomStore.GetRole(room, joinerId);
        return Ok(new RoomMembershipResponse(targetCode, joinerId, role ?? string.Empty));
    }

    [HttpPost("{code}/start")]
    public async Task<IActionResult> StartRoomMatch(string code, [FromBody] StartRoomRequest request)
    {
        var result = _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) => !_roomStore.StartMatchEarly(room, request.PlayerId)
                ? null
                : _stateBuilder.Build(room, role, request.PlayerId),
            errorMessage: "Only the room host can start once the required number of players has joined.",
            returnBadRequestOnNull: true);

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/switch-team")]
    public async Task<IActionResult> SwitchTeam(string code, [FromBody] SwitchTeamRequest request)
    {
        var result = _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) => !_roomStore.SwitchTeam(room, request.PlayerId)
                ? null
                : _stateBuilder.Build(room, role, request.PlayerId),
            errorMessage: "Unable to switch teams right now.",
            returnBadRequestOnNull: true);

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpGet("{code}/state")]
    public IActionResult GetRoomState(string code, [FromQuery] string playerId)
    {
        var room = _roomStore.Find(code);
        if (room == null)
        {
            return NotFound("Room not found.");
        }

        var role = GameRoomStore.GetRole(room, playerId);
        if (role == null)
        {
            return Unauthorized("Invalid player.");
        }

        _roomStore.MarkPlayerSeen(room.Code, playerId, DateTime.UtcNow);
        return Ok(_stateBuilder.Build(room, role, playerId));
    }

    [HttpGet("{code}/chat")]
    public IActionResult GetRoomChat(string code, [FromQuery] string playerId)
    {
        var room = _roomStore.Find(code);
        if (room == null)
        {
            return NotFound("Room not found.");
        }

        var role = GameRoomStore.GetRole(room, playerId);
        if (role == null)
        {
            return Unauthorized("Invalid player.");
        }

        return Ok(_gameplay.GetChatMessages(room, playerId, role));
    }

    [HttpPost("{code}/chat")]
    public IActionResult PostRoomChat(string code, [FromBody] SendRoomChatRequest request)
    {
        var outcome = _gameplay.PostChatMessage(code, request);
        return outcome.IsSuccess
            ? Ok(outcome.State)
            : (outcome.State as IActionResult ?? BadRequest(outcome.ErrorMessage));
    }

    [HttpPost("{code}/category/propose")]
    public async Task<IActionResult> ProposeCategory(string code, [FromBody] ProposeCategoryRequest request)
    {
        var outcome = _gameplay.ProposeCategory(code, request);
        var result = outcome.IsSuccess
            ? Ok(outcome.State)
            : (outcome.State as IActionResult ?? BadRequest(outcome.ErrorMessage));
        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/category/respond")]
    public async Task<IActionResult> RespondCategory(string code, [FromBody] RespondCategoryRequest request)
    {
        var outcome = await _gameplay.RespondCategoryAsync(code, request);
        var result = outcome.IsSuccess
            ? Ok(outcome.State)
            : (outcome.State as IActionResult ?? BadRequest(outcome.ErrorMessage));
        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/select-target")]
    public async Task<IActionResult> SelectTarget(string code, [FromBody] SelectTargetRequest request)
    {
        var outcome = _gameplay.SelectTarget(code, request);
        var result = outcome.IsSuccess
            ? Ok(outcome.State)
            : (outcome.State as IActionResult ?? BadRequest(outcome.ErrorMessage));
        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/questions")]
    public async Task<IActionResult> SubmitQuestion(string code, [FromBody] AskRoomQuestionRequest request)
    {
        var outcome = _gameplay.SubmitQuestion(code, request);
        var result = outcome.IsSuccess
            ? Ok(outcome.State)
            : (outcome.State as IActionResult ?? BadRequest(outcome.ErrorMessage));
        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/answers")]
    public async Task<IActionResult> SubmitAnswer(string code, [FromBody] AnswerRoomQuestionRequest request)
    {
        var outcome = _gameplay.SubmitAnswer(code, request);
        var result = outcome.IsSuccess
            ? Ok(outcome.State)
            : (outcome.State as IActionResult ?? BadRequest(outcome.ErrorMessage));
        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/guess")]
    public async Task<IActionResult> SubmitGuess(string code, [FromBody] GuessRoomCardRequest request)
    {
        var execution = _gameplay.SubmitGuess(code, request);
        var result = execution.Action.IsSuccess
            ? Ok(execution.Action.State)
            : (execution.Action.State as IActionResult ?? BadRequest(execution.Action.ErrorMessage));

        if (result is OkObjectResult && execution.RoomCode is not null)
        {
            _metrics.GuessesSubmitted.Add(
                1,
                new KeyValuePair<string, object?>("mode", execution.GameMode),
                new KeyValuePair<string, object?>("correct", execution.GuessCorrect ?? false));

            _logger.LogInformation(
                "Guess submitted in room {RoomCode} in mode {GameMode} (correct: {IsCorrect}, status: {Status})",
                execution.RoomCode,
                execution.GameMode,
                execution.GuessCorrect ?? false,
                execution.Status);
        }

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/cards/flip")]
    public IActionResult FlipCard(string code, [FromBody] FlipRoomCardRequest request)
    {
        var outcome = _gameplay.FlipCard(code, request);
        return outcome.IsSuccess
            ? Ok(outcome.State)
            : (outcome.State as IActionResult ?? BadRequest(outcome.ErrorMessage));
    }

    [HttpPost("{code}/reset")]
    public IActionResult ResetBoard(string code, [FromQuery] string playerId)
    {
        var outcome = _gameplay.ResetBoard(code, playerId);
        return outcome.IsSuccess
            ? Ok(outcome.State)
            : (outcome.State as IActionResult ?? BadRequest(outcome.ErrorMessage));
    }

    [HttpPost("{code}/rematch")]
    public async Task<IActionResult> RequestRematch(string code, [FromBody] RematchRequest request)
    {
        var result = _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) =>
            {
                if (room.Status != "GameOver")
                {
                    return null;
                }

                room.RequestRematch(request.PlayerId);
                return _stateBuilder.Build(room, role, request.PlayerId);
            },
            errorMessage: "A rematch can only be requested after the match is over.",
            returnBadRequestOnNull: true);

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    private async Task<IActionResult> BroadcastTurnStateAfterAsync(string roomCode, IActionResult result)
    {
        if (result is OkObjectResult && _roomStore.Find(roomCode) is { } room)
        {
            await _turnNotifier.BroadcastAsync(room);
        }

        return result;
    }

    private int? GetAuthenticatedUserId() =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? userId : null;
}
