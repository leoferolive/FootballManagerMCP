using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.Services;
using FootballManager.Domain.Training;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Training;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Infrastructure.Clients;

// Reads the training calendar and the training squad's own training, and changes them as the game's screens do: a
// player's focus and intensity through his dropdowns' events (the game's own rows as their data), a session through the
// calendar card's edit: begin, pick the session, confirm the new one, commit the week.
internal sealed class TrainingBridgeClient(GameBridge bridge, GameVocabulary vocabulary, GameIds gameIds) : ITrainingGameClient
{
    private const string Selector = "PropertyValue";

    public async Task<TrainingOverview> GetTrainingAsync(CancellationToken cancellationToken = default)
    {
        var calendar = CalendarAsync(cancellationToken);
        var sessions = bridge.GetListAsync<BridgeSessionCategoryDto>(
            OnCalendar()
                .Each(TrainingConstants.CategoryContext, TrainingConstants.FirstCategory, TrainingConstants.LastCategory)
                .Props([TrainingConstants.CategorySessions]),
            cancellationToken);
        var players = bridge.GetListAsync<BridgePlayerTrainingDto>(
            BridgeQuery.FromHuman()
                .List(TrainingConstants.Squad)
                .WithHumanAndTeam()
                .Ref(TrainingConstants.JudgeContext, TrainingConstants.Manager)
                .Props(TrainingConstants.PlayerProperties),
            cancellationToken);
        var keys = vocabulary.KeysAsync(cancellationToken);

        await Task.WhenAll(calendar, sessions, players, keys);

        var squad = (await players).Items.Select(item => item.Values).ToList();
        TrainingSquad.RequireRead(squad);
        var categoryLists = (await sessions).Items;

        // The category list and the per-category reads are both in category order.
        var categories = ((await calendar).Categories ?? []).Select((category, index) =>
        {
            var type = category.Adapt<TrainingSessionCategory>();
            type.Sessions = index < categoryLists.Count ? categoryLists[index].Values.Sessions.Adapt<List<TrainingOption>>() ?? [] : [];
            return type;
        }).ToList();

        return new TrainingOverview
        {
            Weeks = ((await calendar).Weeks ?? []).Adapt<List<TrainingWeek>>(),
            SessionTypes = categories,
            Schedule = (await calendar).Schedule,
            FocusOptions = Union(squad.Select(player => TrainingRows.Of(player.FocusChoices))),
            OutOfPossessionRoleOptions = Union(squad.Select(player => TrainingRows.Roles(player.OutOfPossessionChoices))),
            IntensityOptions = Union(squad.Select(player => TrainingRows.Of(player.IntensityChoices, TrainingConstants.Holidays))),
            Players = squad.BuildAdapter()
                .AddParameters(MappingConfig.RoleKeysParameter, (await keys).Roles(inPossession: true))
                .AdaptToType<List<PlayerTraining>>()
        };
    }

    public async Task EnsureWritableAsync(CancellationToken cancellationToken = default)
    {
        await gameIds.GetForWriteAsync(WriteFeature.Training, cancellationToken);
    }

    public async Task SetFocusAsync(int playerId, long focus, CancellationToken cancellationToken = default)
    {
        var focusTypeField = (await gameIds.GetForWriteAsync(WriteFeature.Training, cancellationToken)).FocusTypeField;
        // The player's focus record with the new row, field by field in the game's order.
        var data = new Dictionary<string, string>();

        foreach (var (field, source) in TrainingConstants.FocusFields(focusTypeField))
        {
            data[field] = $"@{TrainingConstants.FocusRecord}.{source}";
        }

        data[TrainingConstants.FocusRowField] = $"@{TrainingConstants.FocusRows}[{Selector}={focus}].RowData";
        data[TrainingConstants.FocusChoicesField] = $"@{TrainingConstants.FocusRecord}.{TrainingConstants.FocusChoicesField}";

        await bridge.WriteAsync<JsonElement>(
            OnPlayerTraining(playerId).ToWrite("/native",
                ("event", TrainingConstants.FocusEvent),
                ("data", JsonSerializer.Serialize(data)),
                ("template", "none")),
            cancellationToken);
    }

    public async Task<List<PositionChoice>> GetPositionChoicesAsync(int playerId, CancellationToken cancellationToken = default)
    {
        var rows = await PositionRowsAsync(playerId, cancellationToken);
        var keys = (await vocabulary.KeysAsync(cancellationToken)).Roles(inPossession: true);

        return rows.Where(row => row.ChildList is { Count: > 0 }).Select(row => new PositionChoice
        {
            Position = PositionCodeOf(row.RowData!.PropertyValue)!,
            Label = row.RowData.DisplayValue ?? string.Empty,
            Roles = row.ChildList!.Where(role => role.PropertyValue?.PropertyValue is not null).Select(role => new RoleChoice
            {
                Key = keys.GetValueOrDefault(role.PropertyValue!.PropertyValue!.Value) ?? role.PropertyValue.PropertyValue.Value.ToString(),
                Label = role.DisplayValue ?? string.Empty
            }).ToList()
        }).Where(choice => choice.Position is not null).ToList();
    }

    public async Task SetPositionAsync(int playerId, string position, string? role, CancellationToken cancellationToken = default)
    {
        await gameIds.GetForWriteAsync(WriteFeature.Training, cancellationToken);
        var rows = await PositionRowsAsync(playerId, cancellationToken);
        string entry;

        if (position == TrainingService.Match)
        {
            entry = $"@{TrainingConstants.PositionRows}[{Selector}=0]";
        }
        else
        {
            var keys = (await vocabulary.KeysAsync(cancellationToken)).Roles(inPossession: true);
            var row = rows.FirstOrDefault(r => r.ChildList is { Count: > 0 } && PositionCodeOf(r.RowData?.PropertyValue) == position)
                      ?? throw new GameRejectedException($"The game doesn't offer {position} for this player.");
            var index = row.ChildList!.FindIndex(r => r.PropertyValue?.PropertyValue is { } mask
                                                      && (keys.GetValueOrDefault(mask) ?? mask.ToString()) == role);

            if (index < 0)
            {
                throw new GameRejectedException($"The game doesn't offer the role {role} in {position} for this player.");
            }

            entry = $"@{TrainingConstants.PositionRows}[{Selector}={row.RowData!.PropertyValue}].ChildList.{index}";
        }

        // The record as it is, with the new row.
        var data = TrainingConstants.PositionFields.ToDictionary(
            field => field, field => $"@{TrainingConstants.PositionRecord}.{field}");
        data[TrainingConstants.PositionRowField] = entry;

        await bridge.WriteAsync<JsonElement>(
            OnPlayerTraining(playerId).ToWrite("/native",
                ("event", TrainingConstants.PositionEvent),
                ("data", JsonSerializer.Serialize(data)),
                ("template", "none")),
            cancellationToken);
    }

    private async Task<List<BridgePositionRowDto>> PositionRowsAsync(int playerId, CancellationToken cancellationToken)
    {
        var list = await ValuesAsync<BridgePositionListDto>(OnPlayerTraining(playerId).Props([TrainingConstants.PositionRows]), cancellationToken);
        return list.Rows ?? [];
    }

    private static string? PositionCodeOf(ulong? mask)
    {
        return mask is { } value ? PositionMasks.ToPosition(value)?.Code : null;
    }

    public async Task SetOutOfPossessionRoleAsync(int playerId, long role, CancellationToken cancellationToken = default)
    {
        await gameIds.GetForWriteAsync(WriteFeature.Training, cancellationToken);
        // The player's out-of-possession record with the new row, as the game's own dropdown sends it.
        var data = new Dictionary<string, string>();

        foreach (var field in TrainingConstants.OutOfPossessionFlags)
        {
            data[field] = $"@{TrainingConstants.OutOfPossessionRecord}.{field}";
        }

        data[TrainingConstants.OutOfPossessionRowField] = $"@{TrainingConstants.OutOfPossessionRows}[{Selector}={role}]";

        await bridge.WriteAsync<JsonElement>(
            OnPlayerTraining(playerId).ToWrite("/native",
                ("event", TrainingConstants.OutOfPossessionEvent),
                ("data", JsonSerializer.Serialize(data)),
                ("template", "none")),
            cancellationToken);
    }

    public async Task SetIntensityAsync(int playerId, long intensity, CancellationToken cancellationToken = default)
    {
        await gameIds.GetForWriteAsync(WriteFeature.Training, cancellationToken);

        await bridge.WriteAsync<JsonElement>(
            OnPlayerTraining(playerId).ToWrite("/native",
                ("event", TrainingConstants.IntensityEvent),
                ("field", $"Data:@{TrainingConstants.IntensityRows}[{Selector}={intensity}].RowData"),
                ("template", "none")),
            cancellationToken);
    }

    public async Task SetSessionAsync(string date, int slot, int current, int session, CancellationToken cancellationToken = default)
    {
        // The card carries the day's own date, taken from the week that holds it.
        var weeks = (await CalendarAsync(cancellationToken)).Weeks ?? [];
        var cardDate = (await gameIds.GetForWriteAsync(WriteFeature.Training, cancellationToken)).CardDateField;
        var day = weeks.SelectMany((week, index) => week.Days().Select(d => (Week: index, d.Name, d.Day)))
            .FirstOrDefault(d => d.Day?.Date == date);

        if (day.Day is null)
        {
            throw new GameRejectedException($"The training calendar doesn't show {date} in this week or the next.");
        }

        var card = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            [cardDate] = $"@{TrainingConstants.Weeks}[{day.Week}].{day.Name}.Date",
            ["SessionIndex"] = $"u:{slot}",
            ["SessionType"] = current
        });

        await SendAsync(TrainingConstants.BeginSessionEdit, ("data", card), cancellationToken);
        await SendAsync(TrainingConstants.SelectSession, ("data", card), cancellationToken);
        await SendAsync(TrainingConstants.ConfirmSession,
            ("data", JsonSerializer.Serialize(new Dictionary<string, object> { ["SessionType"] = session })), cancellationToken);
        await SendAsync(TrainingConstants.CommitSessionEdit, ("data", "null"), cancellationToken);
    }

    private Task<BridgeTrainingCalendarDto> CalendarAsync(CancellationToken cancellationToken)
    {
        return ValuesAsync<BridgeTrainingCalendarDto>(
            OnCalendar().Props([TrainingConstants.Weeks, TrainingConstants.Categories, TrainingConstants.Schedule]), cancellationToken);
    }

    private Task SendAsync(string nativeEvent, (string Name, string Value) data, CancellationToken cancellationToken)
    {
        return bridge.WriteAsync<JsonElement>(
            OnCalendar().ToWrite("/native", ("event", nativeEvent), data, ("template", "none")),
            cancellationToken);
    }

    private async Task<T> ValuesAsync<T>(BridgeQuery query, CancellationToken cancellationToken) where T : new()
    {
        return (await bridge.GetRecordAsync<T>(query, cancellationToken)).Values;
    }

    private static BridgeQuery OnCalendar()
    {
        return BridgeQuery.FromHuman()
            .Base(TrainingConstants.Calendar)
            .WithHumanAndTeam()
            .Ref(TrainingConstants.DateContext, TrainingConstants.Today);
    }

    private static BridgeQuery OnPlayerTraining(int playerId)
    {
        return BridgeQuery.FromHuman()
            .Base(TrainingConstants.PlayerTrainingOf(playerId))
            .WithHumanAndTeam()
            .Ref(TrainingConstants.JudgeContext, TrainingConstants.Manager);
    }

    // Every choice the squad's dropdowns offer, once each, by id.
    private static List<TrainingOption> Union(IEnumerable<IEnumerable<Dtos.BridgeOptionDto>> lists)
    {
        return lists.SelectMany(rows => rows)
            .GroupBy(row => row.PropertyValue)
            .Select(group => group.First())
            .OrderBy(row => row.PropertyValue)
            .ToList()
            .Adapt<List<TrainingOption>>();
    }
}
