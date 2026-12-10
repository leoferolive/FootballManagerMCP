namespace FootballManager.Api.Requests.Tactics.Editing;

public class TakerListRequest
{
    /// <summary>corners, freeKickDirect, freeKickWide, freeKickLong or throwIns.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>"left" or "right": the foot of the takers in this list (not a pitch side).</summary>
    public string Foot { get; set; } = string.Empty;

    /// <summary>The whole list, first is the main taker; FM ids from get_squad. Players not named leave the list.</summary>
    public List<int> Players { get; set; } = [];
}

public class AssistantRequest
{
    public string Kind { get; set; } = string.Empty;

    /// <summary>left, right or both: the feet whose lists the assistant fills.</summary>
    public string Feet { get; set; } = string.Empty;
}

public class InstructionRequest
{
    public string Kind { get; set; } = string.Empty;

    /// <summary>The routine's place (0 is the first), as get_tactics lists them.</summary>
    public int Routine { get; set; }

    /// <summary>The category's type number, as get_tactics lists it.</summary>
    public int Category { get; set; }

    /// <summary>The spot's slot in its category.</summary>
    public int Slot { get; set; }

    /// <summary>The instruction's label among the spot's options, in the game's language.</summary>
    public string Instruction { get; set; } = string.Empty;
}

public class SpotMoveRequest
{
    public string Kind { get; set; } = string.Empty;
    public int Routine { get; set; }
    public int FromCategory { get; set; }
    public int FromSlot { get; set; }
    public int ToCategory { get; set; }
    public int ToSlot { get; set; }
}

public class SetSetPiecesRequest
{
    /// <summary>Whole ordered taker lists to set.</summary>
    public List<TakerListRequest> Takers { get; set; } = [];

    /// <summary>Asks the set-piece coach or assistant to fill taker lists.</summary>
    public List<AssistantRequest> Assistant { get; set; } = [];

    /// <summary>FM ids in the order the penalties are taken; naming only the first ones leaves the rest in their order.</summary>
    public List<int>? PenaltyOrder { get; set; }

    /// <summary>Routine spots' instructions.</summary>
    public List<InstructionRequest> Instructions { get; set; } = [];

    /// <summary>Routine spots dragged onto another's place.</summary>
    public List<SpotMoveRequest> Moves { get; set; } = [];
}
