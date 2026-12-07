# Run with pwsh after a Dev build. Only pure value-type helpers are invoked, without an ECS world.
param([string]$AssemblyPath = "$env:CSII_LOCALMODSPATH\DedicatedTurnLanesDev\DedicatedTurnLanesDev.dll")
$ErrorActionPreference = 'Stop'
foreach ($name in 'Unity.Mathematics','Unity.Collections','Unity.Entities','UnityEngine.CoreModule','Game') {
    [void][Reflection.Assembly]::LoadFrom("$env:CSII_MANAGEDPATH\$name.dll")
}
$mod = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $AssemblyPath).Path)
function ToolType($name) { $mod.GetType("PocketTurnLanes.Tool.$name", $true) }
function Counts($forward, $backward) {
    $counts = [Activator]::CreateInstance((ToolType 'PrefabMatching.RoadLaneCounts'))
    $counts.Forward = $forward
    $counts.Backward = $backward
    $counts
}
function Check([bool]$ok, $case) {
    if (!$ok) { throw "Failed: $case" }
    "PASS $case"
}

$access = (ToolType 'NetTopologyHelpers').GetMethod('AllowsPersonalCars')
$lane = [Game.Prefabs.CarLaneData]::new()
$lane.m_RoadTypes = [Game.Net.RoadTypes]::Car
Check ($access.Invoke($null, @($lane))) 'Unrestricted road'
$lane.m_RestrictedCarTypes = [Game.Vehicles.CarTypes]::DeliveryTruck
Check ($access.Invoke($null, @($lane))) 'Truck restriction does not block cars'
$lane.m_RestrictedCarTypes = $lane.m_RestrictedCarTypes -bor [Game.Vehicles.CarTypes]::PersonalCar
Check (!$access.Invoke($null, @($lane))) 'Road Builder combined restriction mask'
$lane.m_RestrictedCarTypes = [Game.Vehicles.CarTypes]::None
$lane.m_RoadTypes = [Game.Net.RoadTypes]::Bicycle
Check (!$access.Invoke($null, @($lane))) 'Bicycle-only lane'

function Profile($forward, $backward, $restrictedForward = 0, $restrictedBackward = 0) {
    $profile = [Activator]::CreateInstance((ToolType 'PrefabMatching.RoadLaneProfile'))
    $profile.PersonalCarCounts = Counts $forward $backward
    $profile.RestrictedCarCounts = Counts $restrictedForward $restrictedBackward
    $profile.RoadCounts = Counts ($forward + $restrictedForward) ($backward + $restrictedBackward)
    $profile
}
$constructor = (ToolType 'PrefabMatching.PocketCarLaneRequirement').GetConstructors()[0]
$target = Profile 2 1 1
$need = $constructor.Invoke(@((Profile 2 1), $false))
Check (!$need.MatchesCandidate([ref]$target, $false)) 'A third physical lane reserved for transit is insufficient'
$target = Profile 3 1
Check ($need.MatchesCandidate([ref]$target, $false)) 'One extra incoming car lane'
Check (!$need.MatchesCandidate([ref]$target, $true)) 'Wrong direction'
$target = Profile 3 0
Check (!$need.Matches([ref]$target, $false)) 'No losing an outgoing lane'
$target = Profile 1 3
Check ($need.Matches([ref]$target, $true)) 'Reversed live edge'
$start = $constructor.Invoke(@((Profile 0 2), $true))
$target = Profile 0 3
Check ($start.Matches([ref]$target, $true)) 'One-way approach at start node'
$bus = $constructor.Invoke(@((Profile 2 1 1), $false))
$target = Profile 4 1
Check (!$bus.MatchesCandidate([ref]$target, $false)) 'No converting an existing bus-only lane into car capacity'
$target = Profile 3 1 1
Check ($bus.MatchesCandidate([ref]$target, $false)) 'Retain the bus lane and gain a car lane'
$target = Profile 3 1 0 1
Check (!$bus.MatchesCandidate([ref]$target, $false)) 'A bus lane on the wrong side does not replace the original'
$target = Profile 1 3 0 1
Check ($bus.MatchesCandidate([ref]$target, $true)) 'Reversed replacement preserves directional restrictions'
$structural = [Activator]::CreateInstance((ToolType 'PrefabMatching.PocketCarLaneRequirement'))
$target = Profile 2 1 1
Check ($structural.MatchesCandidate([ref]$target, $false) -and !$need.MatchesCandidate([ref]$target, $false)) 'Stored preference may survive a temporary restriction without becoming selectable'
$target = Profile 1 3 2
$invert = $false
Check ($need.TryOrientRoadLayout([ref]$target, (Counts 3 3), [ref]$invert) -and $invert) 'Physically symmetric, access only works reversed'

$endpoint = ToolType 'Traffic.LaneEndpoint'
function RoadEndpoint {
    $value = [Activator]::CreateInstance($endpoint)
    $value.RoadTypes = [Game.Net.RoadTypes]::Car
    $value.PathMethods = [Game.Pathfind.PathMethod]::Road
    $value.LaneFlags = [Game.Prefabs.LaneFlags]::Road
    $value
}
$source = RoadEndpoint
$targetLane = RoadEndpoint
$edge = [Unity.Entities.Entity]::new()
$edge.Index = 42
$targetLane.Edge = $edge
$targetLane.LaneIndex = 1
$road = [Game.Pathfind.PathMethod]::Road
$track = [Game.Pathfind.PathMethod]::Track
$preserve = (ToolType 'Traffic.TrafficPathMethods').GetMethod('GetOuterPreservationPathMethod')
$rewrite = (ToolType 'Traffic.TrafficCenterMappingBuilder').GetMethod('GetCenterRoadRewriteMethod',[Reflection.BindingFlags]'NonPublic,Static')
Check ($preserve.Invoke($null, @(($road -bor $track), $source, $targetLane)) -eq $track) 'Ordinary road rewrite keeps shared track'
Check ($rewrite.Invoke($null, @($road, $source, $targetLane)) -eq $road) 'Ordinary center connection'
$targetLane.RestrictedCarTypes = [Game.Vehicles.CarTypes]::PersonalCar
Check ($preserve.Invoke($null, @(($road -bor $track), $source, $targetLane)) -eq ($road -bor $track)) 'Restricted bus and tram connection preserved'
Check ($rewrite.Invoke($null, @($road, $source, $targetLane)) -eq 0) 'No center shift onto restricted lane'

$sources = [Array]::CreateInstance($endpoint, 1)
$targets = [Array]::CreateInstance($endpoint, 2)
$sources[0] = $source
$targets[0] = RoadEndpoint
$through = $targets[0]
$through.Edge = $edge
$targets[0] = $through
$targets[1] = $targetLane
$build = (ToolType 'Traffic.TrafficLaneMappingBuilder').GetMethod('TryBuildDesiredMappings')
$arguments = @($sources, $targets, 1, 0, $null, $false)
# Leave any diagnostic formatter null. The final three parameters are mappings, mappingSource and reason.
$arguments += [object[]]::new($build.GetParameters().Length - $arguments.Length)
Check (!$build.Invoke($null, $arguments) -and $arguments[-1] -like 'branch restricted*') 'No branch to restricted lane'
$targetLane.RestrictedCarTypes = [Game.Vehicles.CarTypes]::None
$targets[1] = $targetLane
Check ($build.Invoke($null, $arguments) -and $arguments[-3].Length -eq 2) 'Ordinary split keeps through lane and adds branch'
$source.RestrictedCarTypes = [Game.Vehicles.CarTypes]::PersonalCar
$sources[0] = $source
Check (!$build.Invoke($null, $arguments)) 'No branch from restricted lane'

$classifier = ToolType 'PrefabMatching.CustomRoadAssetSourceFeatureClassifier'
$runtime = $classifier.GetMethod('GetRuntimeFeatures')
$tram = Profile 2 1
$tram.TramTrackCounts = Counts 1 0
$tram.PublicTransportTramCounts = Counts 1 0
Check ([int]$runtime.Invoke($null, @($tram, $tram.RoadCounts, $false)) -eq 3) 'Forward tram and public transport'
Check ([int]$runtime.Invoke($null, @($tram, $tram.RoadCounts, $true)) -eq 7) 'Reverse asymmetric source adds reverse bit'
Check ([int]$runtime.Invoke($null, @($tram, (Counts 2 2), $true)) -eq 3) 'Symmetric road has no reverse bit'

$factory = (ToolType 'PrefabMatching.ReplacementPrefabMatcher').GetMethod(
    'CreateSourceReplacementContext', [Reflection.BindingFlags]'NonPublic,Static')
$independent = Profile 2 1
$independent.IndependentTramCounts = Counts 1 0
$independent.TramTrackCounts = Counts 1 0
$context = $factory.Invoke($null, @($null, $null, $null, $null, $false, '', $false, $independent, $false, $null, $false))
Check ($context.DesiredCounts.Forward -eq 3 -and $context.OriginalEffectiveCounts.Forward -eq 3 -and
       $context.DesiredEffectiveCounts.Forward -eq 4) 'Independent tram added only to effective counts'
Check (!$context.HasUpgraded -and $context.TramUpgradeFlags.m_Left -eq [Game.Prefabs.CompositionFlags+Side]::PrimaryTrack) 'Synthesized tram flags do not mark road upgraded'
$startContext = $factory.Invoke($null, @($null, $null, $null, $null, $false, '', $true, $independent, $true, $null, $true))
Check ($startContext.HasUpgraded -and $startContext.DesiredCounts.Backward -eq 2 -and
       $startContext.CarRequirement.Equals($structural)) 'Start side structural check preserves upgrade and bypasses car requirement'
