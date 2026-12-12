# Invoked by ModRegression.ps1 with its loaded assembly and Check helper.
param([Reflection.Assembly]$Mod)
$ErrorActionPreference = 'Stop'
[void][Reflection.Assembly]::LoadFrom("$env:CSII_MANAGEDPATH\Colossal.Core.dll")
$locales = 'en-US','de-DE','es-ES','fr-FR','it-IT','ja-JP','ko-KR','pl-PL','pt-BR','ru-RU','zh-HANS','zh-HANT'
$prefix = 'PocketTurnLanes.L10N.lang.'
$resources = $Mod.GetManifestResourceNames() | Where-Object { $_.StartsWith($prefix) }
$expected = $locales | ForEach-Object { "$prefix$_.json" }
Check (!(Compare-Object $expected $resources -CaseSensitive)) 'All 12 game locales embedded with exact IDs'
$expand = $Mod.GetType('PocketTurnLanes.L10N.OptionsLocalizationLoader', $true).GetMethod(
    'Expand', [Reflection.BindingFlags]'NonPublic,Static')
$fallback = @{}
foreach ($locale in $locales) {
    $reader = [IO.StreamReader]::new($Mod.GetManifestResourceStream("$prefix$locale.json"))
    try { $json = $reader.ReadToEnd() } finally { $reader.Dispose() }
    $file = "$PSScriptRoot\..\PocketTurnLanes\L10N\lang\$locale.json"
    if ($json -cne [IO.File]::ReadAllText($file)) { throw "Stale embedded locale $locale" }
    $entries = [Colossal.Json.JSON]::Load($json).Make[System.Collections.Generic.Dictionary[string,string]]()
    if ($locale -eq 'en-US') { $english = $entries }
    Check (!(Compare-Object $english.Keys $entries.Keys -CaseSensitive)) "$locale matches English keys"
    foreach ($key in $english.Keys) {
        $value = $entries[$key]
        $tokens = [regex]::Matches($value, '\{[^}]+\}').Value -join ','
        $expectedTokens = [regex]::Matches($english[$key], '\{[^}]+\}').Value -join ','
        if ([string]::IsNullOrWhiteSpace($value) -or $tokens -cne $expectedTokens) {
            throw "$locale missing text or incorrect placeholders for $key"
        }
    }
    foreach ($channel in 'Stable','Alpha','Dev') {
        $suffix = if ($channel -eq 'Stable') { '' } else { $channel }
        $id = "DedicatedTurnLanes$suffix"
        $name = "$($entries['ModName']) $suffix".TrimEnd()
        $dict = $expand.Invoke($null, @($entries, $id, $channel, $fallback[$channel]))
        if ($dict.Count -ne ($english.Count - 1) -or $dict["Options.SECTION[$id.PocketTurnLanes.Mod]"] -cne $name -or
            $dict["Assets.NAME[$($id)ToolEntry]"] -cne $name -or !$dict.ContainsKey("$id.UI.CustomRoadAssetMatches.Title") -or
            ($dict.Keys -match '[{}]') -or ($dict.Values -match '[{}]')) {
            throw "Invalid channel expansion for $locale $channel"
        }
        if ($locale -eq 'en-US') { $fallback[$channel] = $dict }
    }
}

$partial = [Collections.Generic.Dictionary[string,string]]::new()
$partial['ModName'] = 'Test'
$partial['{ModId}.UI.CustomRoadAssetMatches.NoSources'] = ' '
$partial['{ModId}.UI.CustomRoadAssetMatches.Title'] = 'Test title'
$merged = $expand.Invoke($null, @($partial, 'DedicatedTurnLanesDev', 'Dev', $fallback.Dev))
$panel = 'DedicatedTurnLanesDev.UI.CustomRoadAssetMatches'
Check ($merged["$panel.NoSources"] -ceq 'No matching source roads.' -and
       $merged["$panel.NoTargets"] -ceq 'No compatible target roads.' -and
       $merged["$panel.Title"] -ceq 'Test title' -and $fallback.Dev["$panel.Title"] -ceq 'Road Asset Matches') 'English fallback for blank and missing entries is isolated'

# Avoid constructing game settings or loading a city. Read only the status property.
$settings = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject(
    $Mod.GetType('PocketTurnLanes.Options.DedicatedTurnLaneSettings', $true))
$state = $Mod.GetType('PocketTurnLanes.Tool.Traffic.TrafficIntegrationState', $true)
$status = $state.GetField('s_Status', 'NonPublic,Static').GetValue($null)
$before = $status.DetectionCompleted, $status.DetectedOnLoad
try {
    foreach ($case in 'NotChecked','NotDetected','Detected') {
        $status.DetectionCompleted = $case -ne 'NotChecked'
        $status.DetectedOnLoad = $case -eq 'Detected'
        $actual = $settings.TrafficStatus
        Check ($actual.id -ceq "$($Mod.GetName().Name).TrafficStatus.$case" -and
               $actual.value -ceq $english["{ModId}.TrafficStatus.$case"] -and
               $state::ShowTrafficMissingWarning() -eq ($case -eq 'NotDetected')) "Traffic status and warning $case"
    }
} finally {
    $status.DetectionCompleted, $status.DetectedOnLoad = $before
}

$option = [Activator]::CreateInstance((ToolType 'PrefabMatching.RoadAssetPrefabOption'))
$option.PrefabName = 'Road'
$option.DisplayName = 'Road name'
$option.DisplayNameKeys = [Collections.Generic.List[string]]@('Assets.NAME[Road]', 'Assets.NAME[Alias "A"]')
$serializer = $Mod.GetType('PocketTurnLanes.Systems.Tool.IntersectionTool.CustomRoadAssetMatchJson', $true)
$result = $serializer::BuildSourceSelection('Road', $true, $option, @($option), 0, '') | ConvertFrom-Json
Check ($result.source.displayName -ceq 'Road name' -and
       $result.targets[0].displayNameKeys[1] -ceq $option.DisplayNameKeys[1] -and
       ($result.source.displayNameKeys -join ',') -ceq ($option.DisplayNameKeys -join ',')) 'UI response preserves ordered, escaped road name keys'
