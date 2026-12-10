Staff fixtures. `staff-list.json` is the shape of the plugin's answer for `Team.StaffAllList` read with the user's
manager and team as contexts (FM27 27.2.0), with synthetic names and ids: no raw capture is kept here. An attribute not
applicable to a person has `PropertyValue` 0 and `DisplayString` "-"; board members have no contract (`HasEndDate`
false, no `EndDate`) and every attribute at 0.

Responsibilities fixtures (`responsibility-*.json`, `responsibilities-*.json`): the shape of the plugin's answers for
the responsibilities edit session (`Club.TeamSettingsEditSession.ResponsibilityTabList`, then a tab's
`ResponsibilityGroupList`, then a group's `ResponsibilityList`), FM27 27.2.0, trimmed to two tabs with synthetic names
and ids. A group repeats per team (team type -1 first team, 18 under-20, 29 under-17). Tab counts stay pending.
