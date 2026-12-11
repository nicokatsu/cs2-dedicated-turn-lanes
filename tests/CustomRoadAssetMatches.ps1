# Run by ModRegression.ps1. Exercise the real rule store and JSON without a game world or settings writes.
param([Reflection.Assembly]$Mod)

[void][Reflection.Assembly]::LoadFrom("$env:CSII_MANAGEDPATH\Colossal.Core.dll")
$storeType = $Mod.GetType('PocketTurnLanes.Options.CustomRoadAssetMatchRuleStore', $true)
$instance = [Reflection.BindingFlags]'Instance,NonPublic'
$newStore = $storeType.GetConstructors($instance)[0]
$refresh = $storeType.GetMethod('Refresh', $instance)
$setRule = $storeType.GetMethod('SetRule', $instance)
$deleteRule = $storeType.GetMethod('DeleteRule', $instance)
$candidates = $storeType.GetMethod('GetCandidateRules', $instance)
$features = $Mod.GetType('PocketTurnLanes.CustomRoadAssetSourceFeatures', $true)
$plain = [Enum]::Parse($features, 'None')
$tram = [Enum]::Parse($features, 'Tram')
$failure = $Mod.GetType('PocketTurnLanes.RoadAssetMatchFailure', $true)
$validation = $Mod.GetType('PocketTurnLanes.StoredMatchValidation', $true).GetConstructors()[0]
$disk = @{ Json = '{"A":"B","v2|0|C":"D"}'; Writes = 0 }
$save = [Action[string,string]]{
    param($json, $reason)
    $disk.Json = $json
    $disk.Writes++
}
$log = [Action[string]]{ param($message) }
function ReadRuleStore {
    $newStore.Invoke(@($disk.Json, $save, $log))
}

# Only the current prefab list and matcher decisions are simulated. Never filter the saved JSON in the test.
$roads = @()
$mandatory = $plain
$blocked = @{}
$validate = [System.Management.Automation.LanguagePrimitives]::ConvertTo({
    param($rule)
    $mask = if ($rule.SourcePrefabName -eq 'A' -and 'A' -in $roads) { $mandatory } else { $plain }
    $reason = if ($rule.SourcePrefabName -notin $roads) { 'SourceMissing' }
              elseif ($rule.TargetPrefabName -notin $roads) { 'TargetMissing' }
              else { $blocked[$rule.TargetPrefabName] ?? 'None' }
    $validation.Invoke(@([Enum]::Parse($failure, $reason), $mask, $null))
}, $refresh.GetParameters()[0].ParameterType)
function ReadVisibleRules([string]$reason = 'state-read', [int]$removed = 0) {
    $values = @($validate, $reason, 0)
    $visible = $refresh.Invoke($store, $values)
    if ($values[2] -ne $removed) { throw "Unexpected removal count for $reason. Expected $removed, got $($values[2])" }
    return ,$visible
}

$store = ReadRuleStore
foreach ($action in 'state-read', 'source-search', 'source-select', 'target-search') {
    Check ((ReadVisibleRules $action).Count -eq 0 -and $disk.Writes -eq 0) "Empty prefab list keeps both saved rules ($action)"
}
$roads = @('A', 'C', 'D')
$visible = ReadVisibleRules
Check ($visible.Count -eq 1 -and $visible[0].SourcePrefabName -eq 'C' -and $disk.Writes -eq 0) 'Partial list hides missing target and shows available pair'
$roads = @('B', 'C', 'D', 'E')
Check ((ReadVisibleRules).Count -eq 1 -and $disk.Writes -eq 0) 'Missing source does not trigger a save'
Check ($setRule.Invoke($store, @('C', $plain, 'E', $null)) -and $disk.Writes -eq 1) 'Edit another rule with missing source'
$store = ReadRuleStore
$roads = @('A', 'B', 'C', 'E')
Check ((ReadVisibleRules).Count -eq 2 -and $candidates.Invoke($store, @('A', $plain))[0].TargetPrefabName -eq 'B' -and
       $candidates.Invoke($store, @('C', $plain))[0].TargetPrefabName -eq 'E') 'Both matches survive reload and become candidates'

foreach ($reason in 'SourceDataMissing', 'TargetLaneProfileMissing', 'Locked', 'NotInPlayset') {
    $blocked = @{ B = $reason }
    Check ((ReadVisibleRules).Count -eq 1 -and $disk.Writes -eq 1) "Defer $reason without persisting a filtered list"
    $blocked = @{}
    Check ((ReadVisibleRules).Count -eq 2 -and $disk.Writes -eq 1) "Recover from $reason on the next read"
}
$roads = @('A', 'C', 'E')
$blocked = @{ E = 'Incompatible' }
Check ((ReadVisibleRules 'source-search' 1).Count -eq 0 -and $disk.Writes -eq 2) 'Clean confirmed incompatibility alongside missing target'
$store = ReadRuleStore
$roads += 'B'
Check ((ReadVisibleRules).Count -eq 1 -and (ReadVisibleRules)[0].TargetPrefabName -eq 'B') 'Cleanup saves the full retained set'
Check ($deleteRule.Invoke($store, @('A', $plain, $null)) -and $disk.Writes -eq 3) 'Explicit deletion saves the requested key'
$store = ReadRuleStore
Check ((ReadVisibleRules).Count -eq 0 -and $disk.Json -eq '{}') 'Explicit deletion survives restart'

$mandatory = $tram
$blocked = @{}
foreach ($json in '{"A":"B","v2|1|A":"T"}', '{"v2|1|A":"T","A":"B"}') {
    $disk.Json = $json
    $store = ReadRuleStore
    $roads = @('A', 'B')
    $visible = ReadVisibleRules
    Check ($visible.Count -eq 1 -and $visible[0].SourceFeatures -eq $plain -and $disk.Json -eq $json) 'Hidden exact match protects the original fallback key'
    $roads = @('A', 'T')
    Check ((ReadVisibleRules)[0].TargetPrefabName -eq 'T' -and $disk.Json -eq $json) 'Hidden legacy rule survives an available exact match'
    $roads += 'B'
    Check ((ReadVisibleRules 'state-read' 1)[0].TargetPrefabName -eq 'T' -and $disk.Json -eq '{"v2|1|A":"T"}') 'Fully available collision preserves the specific match regardless of order'
}
$disk.Json = '{"A":"B","v2|1|A":"T"}'
$store = ReadRuleStore
$roads = @('A', 'B')
$visible = ReadVisibleRules
Check ($deleteRule.Invoke($store, @('A', $visible[0].SourceFeatures, $null)) -and
       $disk.Json -eq '{"v2|1|A":"T"}') 'Delete the visible legacy key without removing the hidden specific rule'
$disk.Json = '{"A":"B"}'
$store = ReadRuleStore
Check ((ReadVisibleRules)[0].SourceFeatures -eq $tram -and $disk.Json -eq '{"v2|1|A":"B"}') 'Canonicalize mandatory features when all roads are ready'

$disk.Json = '{"v2|1|A":"T","v2|5|A":"R"}'
$store = ReadRuleStore
$reverseTram = [Enum]::ToObject($features, 5)
$roads = @('A', 'R', 'U')
Check ((ReadVisibleRules)[0].SourceFeatures -eq $reverseTram -and
       $setRule.Invoke($store, @('A', $reverseTram, 'U', $null))) 'Edit the reverse direction with a missing forward target'
$store = ReadRuleStore
$roads += 'T'
Check ((ReadVisibleRules).Count -eq 2 -and $candidates.Invoke($store, @('A', $tram))[0].TargetPrefabName -eq 'T' -and
       $candidates.Invoke($store, @('A', $reverseTram))[0].TargetPrefabName -eq 'U') 'Restored forward rule stays independent of reverse edits'
$blocked = @{ T = 'Discarded' }
Check ((ReadVisibleRules 'state-read' 1).Count -eq 1 -and $disk.Json -eq '{"v2|5|A":"U"}') 'Explicitly discarded candidates still clean up'
