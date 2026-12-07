using FootballManager.Domain.Scouting;
using FootballManager.Domain.Transfers;

namespace FootballManager.Application.Services;

// The menu the game builds for "Set transfer status" on a squad player, read live on 27.1.1 (in pt-PT; the entries are
// picked by position, never by their text, which follows the game's language):
//   [0] the game's own panel (opens a screen: nothing to run)
//   [1] transfer status:  [0] Listed, [1] Not set
//   [2] loan status:      [0] Available, [1] Not set, [2] Unavailable
//   [3] offer options (13 entries): some accept every offer by themselves, which sells the player without asking the
//       user. Not in scope, and never sent: IsAllowed is the whole list of what may be.
internal static class TransferStatusMenu
{
    public const int TransferGroup = 1;
    public const int LoanGroup = 2;
    private const int OfferOptionsGroup = 3;

    private const int TopEntries = 4;
    private const int TransferEntries = 2;
    private const int LoanEntries = 3;
    private const int OfferOptionEntries = 13;

    // The game's TransferStatusCategory once the entry has taken: 0 listed, 2 not set, and for a loan 1 unavailable.
    public const int ListedCategory = 0;
    public const int UnavailableCategory = 1;
    public const int NotSetCategory = 2;

    /// <summary>Whether the menu has the structure these positions were read on; if not, nothing is picked from it.</summary>
    public static bool IsExpected(List<MenuEntry> menu)
    {
        return menu.Count == TopEntries
               && IsGroup(menu[TransferGroup], TransferEntries)
               && IsGroup(menu[LoanGroup], LoanEntries)
               && menu[OfferOptionsGroup].Children.Count == OfferOptionEntries
               && !menu[0].CanRun
               // "Not set" is the second entry of both groups and reads the same in any language: a cheap check that the
               // positions are the ones read (the leaves' payloads don't show the status they set).
               && menu[TransferGroup].Children[1].Label == menu[LoanGroup].Children[1].Label;
    }

    private static bool IsGroup(MenuEntry group, int entries)
    {
        return group.Children.Count == entries && !group.CanRun;
    }

    public static List<int> PathOf(TransferListing listing) => [TransferGroup, listing == TransferListing.Listed ? 0 : 1];

    public static List<int> PathOf(LoanListing listing) =>
        [LoanGroup, listing switch { LoanListing.Listed => 0, LoanListing.NotSet => 1, _ => 2 }];

    public static int CategoryOf(TransferListing listing) => listing == TransferListing.Listed ? ListedCategory : NotSetCategory;

    public static int CategoryOf(LoanListing listing) => listing switch
    {
        LoanListing.Listed => ListedCategory,
        LoanListing.NotSet => NotSetCategory,
        _ => UnavailableCategory
    };

    /// <summary>The only entries this tool may send: the transfer and loan statuses. Not the panel, not the offer options.</summary>
    public static bool IsAllowed(IReadOnlyList<int> path)
    {
        return path is [TransferGroup, 0 or 1] or [LoanGroup, 0 or 1 or 2];
    }
}
