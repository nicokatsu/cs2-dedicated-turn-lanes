# Dot-sourced by ModRegression.ps1. These checks run against the built DLL without an ECS world.
$policy = ToolType 'Traffic.TrafficReversePolicy'
$road = [Game.Pathfind.PathMethod]::Road
$pocket = TestEntity 61
$outer = TestEntity 62
$expected = [Activator]::CreateInstance($mappingType)
$expected.SourceEdge = $pocket
$expected.SourceLaneIndex = 1
$expected.TargetEdge = $outer
$expected.TargetLaneIndex = 2
$expected.Method = $road
$through = Connector 101 1 2
$through.PathMethods = $road
$through.SourceEdge = $pocket
$through.TargetEdge = $outer
$turn = Connector 102 1 4
$turn.PathMethods = $road
$turn.SourceEdge = $pocket
$turn.TargetEdge = $pocket
$actual = [Array]::CreateInstance($connectorType, 2)
$actual[0] = $through
$actual[1] = $turn
Check (!$policy::CanUseDefault($true, $expected, $actual)) 'A straight plus a same-edge U-turn needs a Traffic override'
Check (!$policy::MaySkipNodeLane($expected, $actual, 0.01)) 'Touching endpoints do not excuse an actual U-turn'
$turn.SourceEdge = $outer
$actual[1] = $turn
Check ($policy::CanUseDefault($true, $expected, $actual)) 'An unrelated direction cannot veto a clean reverse default'
Check (!$policy::CanUseDefault($false, $expected, $actual)) 'Keep explicit through movement without BlockUTurn'
Check (!$policy::CanUseDefault($null, $expected, $actual)) 'Unknown BlockUTurn is not evidence of suppression'
$actual[1] = $through
Check (!$policy::CanUseDefault($true, $expected, $actual)) 'Duplicate road targets are not a clean default'
$actual[1] = $turn
$through.CarFlags = [Game.Net.CarLaneFlags]::Forbidden
$actual[0] = $through
Check (!$policy::CanUseDefault($true, $expected, $actual)) 'Forbidden straight movement cannot pass as a default'
$actual[0] = $turn
Check (!$policy::CanUseDefault($true, $expected, $actual)) 'A missing reverse movement cannot pass as a default'
Check ($policy::MaySkipNodeLane($expected, $actual, 0.09)) 'No node lane is inconclusive for touching endpoints'
Check (!$policy::MaySkipNodeLane($expected, $actual, 0.1)) 'Normal length does not use the short-connection exception'
$keys = (ToolType 'Traffic.TrafficConnectionKeySets')::FromMappings($mappings)
$targets[0] = $toLane
Check ($policy::ExcludeSkippedConnection($expected, $sources, $targets, $actual, $keys) -and $keys.Count -eq 0) 'Initial verification excludes a touching connection from the clone set'
$keys = (ToolType 'Traffic.TrafficConnectionKeySets')::FromMappings($mappings)
$actual[0] = $through
Check (!$policy::ExcludeSkippedConnection($expected, $sources, $targets, $actual, $keys) -and $keys.Count -eq 1) 'Existing forbidden connection cannot use the short-distance exemption'
$trackLane = $fromLane
$trackLane.HasNetTrackLane = $true
Check (!$policy::IsOrdinaryPair($trackLane, $toLane)) 'Leave track sharing to the existing preservation policy'

$writes = [Activator]::CreateInstance((ToolType 'Traffic.TrafficMappingPlan'))
$merge = ToolType 'Traffic.TrafficMappingPlanMerge'
$key = (ToolType 'Traffic.SourceLaneKey').GetConstructors()[0].Invoke(@($pocket, 1))
$other = $expected
$other.SourceEdge = $outer
$other.TargetEdge = $pocket
$merge::AddOrMergeFinal($writes.BySource, $other)
$merge::AddOrMergeFinal($writes.BySource, $expected)
[void]$writes.RoadRepairSourceKeys.Add($key)
$writes.RoadRepairConnections = 2
[void]$writes.PreservationSourceKeys.Add($key)
Check (!$policy::TryLeaveDefault($writes, $expected)) 'Keep a required preservation overlay'
[void]$writes.PreservationSourceKeys.Remove($key)
[void]$writes.StaleUturnSourceKeys.Add($key)
Check (!$policy::TryLeaveDefault($writes, $expected)) 'Retain explicit U-turn suppression from the final merge'
[void]$writes.StaleUturnSourceKeys.Remove($key)
Check ($policy::TryLeaveDefault($writes, $expected) -and !$writes.BySource.ContainsKey($key) -and
    $writes.BySource.Count -eq 1 -and $writes.RoadRepairConnections -eq 1) 'Remove the complete default source without touching the other direction'
Check (!$policy::TryLeaveDefault($writes, $expected) -and $writes.RoadRepairConnections -eq 1) 'A second pass cannot reinsert or double-count a default source'

$pairFrom = [Array]::CreateInstance($endpoint, 2)
$pairTo = [Array]::CreateInstance($endpoint, 2)
foreach ($i in 0,1) {
    $a = RoadEndpoint
    $a.Edge = $pocket
    $a.Lateral = 3 * $i
    $a.LaneIndex = 1 + $i
    $pairFrom[$i] = $a
    $b = RoadEndpoint
    $b.Edge = $outer
    $b.Lateral = 3 * $i
    $b.LaneIndex = 6 + $i
    $pairTo[$i] = $b
}
$actual[0] = Connector 103 1 7
$actual[1] = Connector 104 2 6
$builder = ToolType 'Traffic.TrafficLaneMappingBuilder'
$ordered = $null
$detail = $reason = ''
Check ($builder::TryBuildStraightMappings($pairFrom, $pairTo, $actual, [ref]$ordered, [ref]$detail, [ref]$reason) -and
    $ordered[0].TargetLaneIndex -eq 6 -and $ordered[1].TargetLaneIndex -eq 7) 'Correct crossed reverse connections using unambiguous travel order'
$b.Lateral = 0
$pairTo[1] = $b
Check (!$policy::HasUniqueRank($pairTo, 0)) 'Coincident target lanes cannot authorize a remap'

$entry = [PocketTurnLanes.Tool.Traffic.TrafficSourceSnapshot]::new()
$entry.SourceEdge = $pocket
$entry.SourceLaneIndex = 1
$entry.HasGeneratedBuffer = $true
$entry.ModifiedConnectionEntity = TestEntity 50
$link = [PocketTurnLanes.Tool.Traffic.TrafficGeneratedSnapshot]::new()
$link.SourceEdge = $pocket
$link.SourceLaneIndex = 1
$link.TargetEdge = $outer
$link.TargetLaneIndex = 2
$link.Method = $road
$entry.Connections = @($link)
$edited = $entry
Check ($policy::SameOverride($entry, $edited)) 'Recognize the exact saved automatic connection'
$edited.Connections = @()
Check (!$policy::SameOverride($entry, $edited)) 'Never fill a newly empty player override'
$link.TargetLaneIndex = 3
$edited.Connections = @($link)
Check (!$policy::SameOverride($entry, $edited)) 'An in-place target edit invalidates ownership'
$edited = $entry
$edited.ModifiedConnectionEntity = TestEntity 51
Check (!$policy::SameOverride($entry, $edited)) 'A replacement source record is not our original write'
$edited = $entry
$link.TargetLaneIndex = 2
$link.IsUnsafe = $true
$edited.Connections = @($link)
Check (!$policy::SameOverride($entry, $edited)) 'Protect safety flag edits even when both lane IDs are unchanged'

# unchanged, unique target, default, BlockUTurn, stale target, straight, retry used
Check ($policy::Decide($true,$true,$true,$true,$false,$true,$false) -eq 'Keep') 'Clean default stays untouched'
Check ($policy::Decide($true,$true,$true,$true,$false,$false,$false) -eq 'SpecifyStraight') 'Repair a new automatic U-turn or missing default'
Check ($policy::Decide($true,$true,$true,$false,$false,$true,$false) -eq 'SpecifyStraight') 'Loss of BlockUTurn requires explicit through movement'
Check ($policy::Decide($true,$true,$false,$false,$true,$false,$false) -eq 'Retarget') 'Correct a proven stale target'
Check ($policy::Decide($true,$true,$false,$false,$false,$false,$false) -eq 'Refresh') 'Refresh a good override missing runtime lanes'
Check ($policy::Decide($true,$true,$false,$false,$false,$false,$true) -eq 'Protect') 'Limit refresh to a single attempt'
Check ($policy::Decide($true,$true,$false,$false,$false,$true,$true) -eq 'Keep') 'A successful retry has no further writes'
Check ($policy::Decide($true,$true,$true,$true,$false,$false,$true) -eq 'Protect') 'Do not loop on a failed default correction'
Check ($policy::Decide($false,$true,$false,$false,$true,$false,$false) -eq 'Protect') 'Never rewrite a changed source'
Check ($policy::Decide($true,$false,$false,$false,$true,$false,$false) -eq 'Protect') 'Never guess an ambiguous replacement'
