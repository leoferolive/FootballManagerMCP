# Transfers fixtures

Answers of the MCPFM plugin that `TransferStatusTests` replays for `get_transfer_status`. Each was captured with a plain GET
against a running game (read only), using the same parameters the client sends.

- Captured on 2026-12-06 (game date 2028-07-17): Football Manager 27 27.1.1, game language pt-PT.
- The save is a Brazilian lower-league club ("Real Vilanova"). **Player, club and team names come from the game's database; they are
  not anonymised.**
- Trimmed: the `ids` of every `source` and reference (save-specific record ids). Nothing else was added or re-shaped. Files are
  pretty-printed.

| Fixture | GET on :5121 |
|---|---|
| `squad.json` | `/squad?contexts=true&props=UniqueId,Name,FullContract.EndDate,FullContract.HasEndDate,CanBeOfferedContract,ActiveTransferOffersCount,TransferStatusDetails,LoanStatusDetails,ActiveTransferOffersList,ActiveTransferOffersAndAllInterestsList` (the 39 players; a player with one offer, others with interest, three with a loan listing or hint) |
| `date.json` | `/get?root=Game&props=CurrentGameDate` |
| `reads.json` | One answer per `base`, each `/get?root=Human&contexts=true&base=<key>&props=...`: the clubs of the offers and interests (`Team.Players[<position>].<list>[<n>].Club`, props `UniqueId,Name`), the user's club (`Team.Club`), the transfer activity screen (`Team.Club.TransferActivity`: the list as references), its person (`...TransferActivityPlayerListAll[0]`: `TransferOffers` as references) and its offer (`...TransferOffers[0]`: type, stage, cost, fee text, wage, the clubs and the person). The user's own offer: a free transfer in contract talks. |

## What was found (issue #114)

- `ActiveTransferOffersList` entries are `{Club (ref), Date (yyyy-MM-dd), TotalTransferCost (text), TransferInterestTypeString,
  TransferOfferType (text)}`: only text, no numeric fee, no ids for the type. The one offer seen is a club approaching a player
  whose contract ends ("Fim De Contrato", dated when it ends, cost "0 R$").
- `ActiveTransferOffersAndAllInterestsList` has the same entries plus the clubs that only show interest: type `-`, date `-`, with
  `TransferInterestTypeString` "Interesse activo" or "Falada". Its date is written as the display shows it (01/01/2029).
- The club in an entry is only a reference: its name is read with a path into the list
  (`Team.Players[23].ActiveTransferOffersList[0].Club`, props `Name,UniqueId`).
- `ContextTransferOfferDetails` (the offer's terms) stays pending: the game passes the offer as a context only on its own screen.
- `Team.Club.TransferActivity` is the transfer activity screen, and the one source of the user's own offers. Its
  `TransferActivityPlayerListAll` lists the people with a proposal either way (read as a property: `list=` fails on it); each
  person's `TransferOffers` holds records with `TransferOfferType` (1 = "Transferência"), `TransferOfferStatus` (8 =
  "Contrato"), `TotalTransferCost` as a number, `BuyingClub` and `SellingClub`.
- `LoanStatusDetails` is `TransferStatusDetails` for loans: category 0 with "Listado" (listed), 2 with "Indefinido" (not set; the
  hint can still say the club intends to list him).

## Set transfer status menu (issue #21)

`set-status-menu.json`: the menu of the action `PersonSetPlayersTransferStatus` (1766943801) on a squad player, from
`/get?root=Game&base=Action&ctx=ID:u:1766943801&refList=Records:Human/Club.MainTeam.Players[UniqueId=<id>]&contexts=true&props=Items`
(2026-12-07, pt-PT, same save). Trimmed to `Text`/`ID`/`Event`/`Disabled` and the `ChildList` (`RowData` kept to those three
fields): the payloads (`ActionData`) and record ids are left out. Top entry 0 is the game's own panel (event 0); 1 is the
transfer status (Listed, Not set), 2 the loan status (Available, Not set, Unavailable), 3 the 13 offer options. After a change
`TransferStatusDetails`/`LoanStatusDetails` read `TransferStatusCategory` 0 (listed), 2 (not set), and 1 for a loan marked unavailable.

## Offer terms and renewal fields (issues #22-#24)

`terms-27.2.json`: records read live on 2026-12-10 (FM27 27.2.0, pt-PT, game date 2028-08-16) with plain GETs, **anonymised**:
player and club names replaced ("Player L", "Club B", "User FC"), ids replaced by test ids (the user's club is the 610404 of
`reads.json`, the transfer offer's buyer the 610365 of Abel's offer; the tests set the person and buyer of each record). Values and texts are the game's.

- `loanOffer`: `/get?root=Human&base=Team.Club.TransferActivity.TransferActivityPlayerListAll[0].TransferOffers[0]&props=...` for a
  loan offer received (type 3 "Empréstimo", stage 8 "Contrato"), with the table's terms columns (`TransferActivityTable*`) and
  `CanAcceptOffer`/`CanStallOffer`. Its `TotalTransferCost` 88 is the fee per week in pounds (display "2,4m R$ ... p/m", 2,400 R$ per month).
- `transferOffer`: the same for a transfer offer received ("95m R$" = 15282 raw; m = mil, thousand: 95,000 R$; no add-ons: "-" and "").
- `contract`: a squad player's `FullContract.Wage`, `FullContract.AgreedPlayingTime`, `FullContract.ContractBonuses`,
  `FullContract.ContractClauses` and `ContractRenewalDecisionStaffAdviceString`, as `/squad?props=...` answers them (all 40 players
  answered, about 0.15 s).

Pending on the activity records (not on them): `OfferDate`, `DeadlineDate`, `Fee`, `GuaranteedFee`, `SellingOnFeePercentage`,
`OfferMeetsReleaseClause`, `CanViewOffer`, `CanMakeChangesToOffer`. On a squad player: `ContextTransferOfferDetails`,
`EstimatedWageDemands`, `HasRenewalOffer`, `ContractEditSession` (they need the offer's or the negotiation's own screen).
