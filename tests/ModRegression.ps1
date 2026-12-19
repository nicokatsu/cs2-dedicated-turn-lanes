# Runs the lane suite and checks system-independent tool and Traffic behavior without opening a city.
param([string]$AssemblyPath = "$env:CSII_LOCALMODSPATH\DedicatedTurnLanesDev\DedicatedTurnLanesDev.dll")
. "$PSScriptRoot\CarLaneAccess.ps1" -AssemblyPath $AssemblyPath
& "$PSScriptRoot\CustomRoadAssetMatches.ps1" -Mod $mod

$toolName = 'PocketTurnLanes.Systems.Tool.IntersectionTool.IntersectionToolLifecycle'
$command = $mod.GetType("$toolName+PendingToolCommand", $true)
$pending = $mod.GetType("$toolName+PendingToolCommandState", $true)
$create = $pending.GetMethod('Create')
$empty = [Activator]::CreateInstance($pending)
Check $empty.IsEmpty 'No pending command at startup'
$disable = $create.Invoke($null, @([Enum]::Parse($command, 'Disable'), '', $false, $true, 'RoadTool'))
Check ($disable.DeferredFromToolChanged -and !$disable.SwitchToDefaultTool -and $disable.QueuedActiveToolOrDefault -eq 'RoadTool') 'Deferred cleanup preserves active tool'
Check ($disable.ProcessingReason -eq 'tool disabled') 'Empty disable reason fallback'
$enable = $create.Invoke($null, @([Enum]::Parse($command, 'Enable'), 'ui toggle', $false, $false, ''))
Check (!$enable.IsEmpty -and $enable.ProcessingReason -eq 'ui toggle' -and $enable.QueuedActiveToolOrDefault -eq '<null>') 'Queued enable command metadata'
$lifecycle = [Activator]::CreateInstance($mod.GetType($toolName, $true))
Check (!$lifecycle.IsEnabled -and !$lifecycle.IsEntrySelected -and $lifecycle.ToggleCommand -eq 'Enable') 'Tool starts disabled'
$lifecycle.Queue($enable)
$taken = $empty
Check ($lifecycle.IsEntrySelected -and !$lifecycle.TryTakeDeferredDisable([ref]$taken)) 'Pending enable keeps toolbar selected and is invisible to cleanup runner'
Check ($lifecycle.TryTake([ref]$taken) -and $taken.Command -eq 'Enable' -and !$lifecycle.TryTake([ref]$taken)) 'Enable consumed once'
Check ($lifecycle.SetEnabled($true) -and !$lifecycle.SetEnabled($true) -and $lifecycle.ToggleCommand -eq 'Disable') 'Enable notifies only on a state change'
$lifecycle.Queue($disable)
$lifecycle.Queue($enable)
Check (!$lifecycle.TryTakeDeferredDisable([ref]$taken) -and $lifecycle.TryTake([ref]$taken) -and $taken.Command -eq 'Enable') 'Later enable supersedes deferred cleanup'
$lifecycle.Queue($disable)
Check ($lifecycle.TryTakeDeferredDisable([ref]$taken) -and !$taken.SwitchToDefaultTool -and !$lifecycle.TryTake([ref]$taken)) 'Deferred cleanup cannot run twice'
$cancel = $create.Invoke($null, @([Enum]::Parse($command, 'Disable'), 'ui toggle', $true, $false, 'DTL'))
$lifecycle.Queue($cancel)
Check (!$lifecycle.TryTakeDeferredDisable([ref]$taken) -and $lifecycle.TryTake([ref]$taken) -and $taken.SwitchToDefaultTool) 'UI disable stays on the regular tool update path'
$lifecycle.Queue($enable)
$lifecycle.ClearPending()
Check ($lifecycle.SetEnabled($false) -and !$lifecycle.IsEntrySelected -and !$lifecycle.TryTake([ref]$taken)) 'Disposal clears pending selection'

[void][Reflection.Assembly]::LoadFrom("$env:CSII_MANAGEDPATH\Colossal.Mathematics.dll")
$length = (ToolType 'SplitGeometry.SplitGeometryMath').GetMethod('GetCurveLength', [Reflection.BindingFlags]'NonPublic,Static')
$curve = [Game.Net.Curve]::new()
$bezier = $curve.m_Bezier
$bezier.b = [Unity.Mathematics.float3]::new(1, 0, 0)
$bezier.c = [Unity.Mathematics.float3]::new(2, 0, 0)
$bezier.d = [Unity.Mathematics.float3]::new(3, 0, 0)
$curve.m_Bezier = $bezier
$curve.m_Length = 0.01
Check ([math]::Abs($length.Invoke($null, @($curve)) - 3) -lt 0.001) 'Threshold uses Bezier length'
$curve.m_Length = 1.5
Check ($length.Invoke($null, @($curve)) -eq 1.5) 'Stored length above threshold wins'

$preview = [Activator]::CreateInstance($mod.GetType('PocketTurnLanes.Systems.Tool.IntersectionTool.IntersectionPreviewState', $true))
$preview.RequestApply()
Check ($preview.ClickPending -and !$preview.ShouldApply -and !$preview.VisualPending) 'Early click waits only for split validation'
$preview.FinishValidation($true)
Check ($preview.ShouldApply -and !$preview.VisualPending) 'Early click skips replacement visualization'
$preview.Reset()
$preview.FinishValidation($true)
Check ($preview.VisualPending -and $preview.CandidatesReady -and !$preview.ShouldApply) 'Candidate list is ready while visuals stabilize'
$preview.RequestApply()
Check ($preview.ShouldApply -and !$preview.VisualPending) 'Click interrupts stabilization or settlement'
$preview.Reset()
Check (!$preview.ClickPending -and !$preview.CandidatesReady -and !$preview.VisualPending) 'Hover change cancels pending click and visual work'
$preview.FinishValidation($true)
$preview.FinishVisuals()
$preview.RequestApply()
Check $preview.ShouldApply 'Failed or absent visuals do not veto a validated click'
$preview.Reset()
$preview.RequestApply()
$preview.FinishValidation($false)
Check (!$preview.ClickPending -and !$preview.ShouldApply -and !$preview.VisualPending) 'Empty approach set consumes pending click'

function TestEntity([int]$index) {
    $entity = [Unity.Entities.Entity]::new()
    $entity.Index = $index
    $entity
}
$toolNamespace = 'PocketTurnLanes.Systems.Tool.IntersectionTool'
$plan = [Activator]::CreateInstance($mod.GetType("$toolNamespace.ShortEdgePreviewPlan", $true))
$plan.RemovableNode = TestEntity 10
$plan.Anchor = TestEntity 11
$middle = TestEntity 12
$temp = [Activator]::CreateInstance([Game.Tools.Temp])
$temp.m_Original = $plan.Anchor
$temp.m_Flags = [Game.Tools.TempFlags]::Regenerate
Check ($plan.AcceptsNode($middle, $temp)) 'Allow a regenerated preview copy with the matching direct parent'
Check (!$plan.AcceptsNode($plan.RemovableNode, $temp) -and !$plan.AcceptsNode($plan.Anchor, $temp)) 'Never move the live node or the source anchor'
$temp.m_Original = $plan.RemovableNode
Check (!$plan.AcceptsNode($middle, $temp)) 'Reject a stale generation linked to the live root'
$plan.Anchor = $plan.RemovableNode
Check ($plan.AcceptsNode($middle, $temp)) 'Short-only preview can use the live anchor to identify its copy'
foreach ($flag in 'Delete', 'Cancel') {
    $temp.m_Flags = [Game.Tools.TempFlags]::Regenerate -bor [Game.Tools.TempFlags]$flag
    Check (!$plan.AcceptsNode($middle, $temp)) "Reject unusable temp node ($flag)"
}
$part = [Activator]::CreateInstance($mod.GetType("$toolNamespace.ShortEdgePreviewPart", $true))
$part.Source = TestEntity 31
$part.Prefab = TestEntity 32
$part.Start = TestEntity 33
$part.End = $plan.Anchor
$definition = [Activator]::CreateInstance([Game.Tools.CreationDefinition])
$definition.m_Original = $part.Source
$definition.m_Prefab = $part.Prefab
$course = [Activator]::CreateInstance([Game.Tools.NetCourse])
$start = $course.m_StartPosition
$start.m_Entity = $part.Start
$course.m_StartPosition = $start
$end = $course.m_EndPosition
$end.m_CourseDelta = 1
$end.m_Entity = $part.End
$course.m_EndPosition = $end
Check ($part.Matches($definition, $course)) 'Only a complete, oriented preview course matches'
foreach ($flag in 'Permanent', 'Delete') {
    $definition.m_Flags = [Game.Tools.CreationFlags]$flag
    Check (!$part.Matches($definition, $course)) "Reject non-preview course ($flag)"
}
$definition.m_Flags = [Game.Tools.CreationFlags]::Recreate
$end.m_Entity = TestEntity 99
$course.m_EndPosition = $end
Check (!$part.Matches($definition, $course)) 'Reject changed preview endpoint'

$previewGeometry = ToolType 'SplitGeometry.ShortEdgePreviewGeometry'
$createGeometry = $previewGeometry.GetMethod('TryCreate')
function PreviewGeometry($path, $position, $fromStart, $nearReversed, $outerForward) {
    $values = @($path, [single]$position, $fromStart, $nearReversed, $outerForward, $null)
    if ($createGeometry.Invoke($null, $values)) { $values[5] }
}
$straight = [Colossal.Mathematics.Bezier4x3]::new(
    [Unity.Mathematics.float3]::new(0, 0, 0), [Unity.Mathematics.float3]::new(18.666667, 0, 0),
    [Unity.Mathematics.float3]::new(37.333333, 0, 0), [Unity.Mathematics.float3]::new(56, 0, 0))
$balanced = PreviewGeometry $straight (26.0 / 56.0) $true $true $false
Check ([math]::Abs($balanced.PocketLength - 26) -lt 0.001 -and [math]::Abs($balanced.OuterLength - 30) -lt 0.001) 'Balanced preview uses 26 m split instead of original 19.99 m segment'
$curved = [Colossal.Mathematics.Bezier4x3]::new(
    [Unity.Mathematics.float3]::new(0, -12, 0), [Unity.Mathematics.float3]::new(15, -10, 4),
    [Unity.Mathematics.float3]::new(28, -7, 25), [Unity.Mathematics.float3]::new(52, -6, 27))
foreach ($fromStart in $true, $false) {
    foreach ($nearReversed in $true, $false) {
        foreach ($outerForward in $true, $false) {
            $shape = PreviewGeometry $curved 0.375 $fromStart $nearReversed $outerForward
            $near = if ($nearReversed) { $shape.Pocket.a } else { $shape.Pocket.d }
            $far = if ($outerForward) { $shape.Outer.a } else { $shape.Outer.d }
            $junction = if ($nearReversed) { $shape.Pocket.d } else { $shape.Pocket.a }
            $end = if ($outerForward) { $shape.Outer.d } else { $shape.Outer.a }
            $expected = [Colossal.Mathematics.MathUtils]::Position($curved, [single]0.375)
            Check ($near.Equals($far) -and $shape.Split.Equals($near) -and
                   [Unity.Mathematics.math]::distance($expected, $near) -lt 0.001 -and
                   $junction.Equals($(if ($fromStart) { $curved.a } else { $curved.d })) -and
                   $end.Equals($(if ($fromStart) { $curved.d } else { $curved.a }))) "Curved, graded preview orientation start=$fromStart nearReversed=$nearReversed outerForward=$outerForward"
        }
    }
}
foreach ($invalid in 0, 1, -0.1, [single]::NaN) {
    Check ($null -eq (PreviewGeometry $straight $invalid $true $false $true)) "Invalid split falls back without moving a node ($invalid)"
}
Check ($null -eq (PreviewGeometry ([Activator]::CreateInstance([Colossal.Mathematics.Bezier4x3])) 0.5 $true $false $true)) 'Degenerate curve keeps approximation'

$connectorType = ToolType 'Traffic.ConnectorLane'
$mappingType = ToolType 'Traffic.LaneMapping'
$validatorType = ToolType 'Traffic.TrafficRebuildValidator'
function Connector($index, $from, $to) {
    $lane = [Activator]::CreateInstance($connectorType)
    $entity = [Unity.Entities.Entity]::new()
    $entity.Index = $index
    $lane.Entity = $entity
    $lane.SourceLaneIndex = $from
    $lane.TargetLaneIndex = $to
    $lane
}
function RebuildCheck($direction, $connectors) {
    $validatorType.GetConstructors()[0].Invoke(@($direction, $sources, $targets, $connectors))
}
$sources = [Array]::CreateInstance($endpoint, 1)
$targets = [Array]::CreateInstance($endpoint, 1)
$fromLane = RoadEndpoint
$fromLane.LaneIndex = 1
$sources[0] = $fromLane
$toLane = RoadEndpoint
$toLane.LaneIndex = 2
$targets[0] = $toLane
$mapping = [Activator]::CreateInstance($mappingType)
$mapping.SourceLaneIndex = 1
$mapping.TargetLaneIndex = 2
$mappings = [Array]::CreateInstance($mappingType, 1)
$mappings[0] = $mapping
$connectors = [Array]::CreateInstance($connectorType, 3)
$connectors[0] = Connector 10 5 6
$connectors[1] = Connector 11 3 2
$connectors[2] = Connector 12 1 4
$validator = RebuildCheck 'forward' $connectors
$existing = $missing = 0
$reason = ''
Check ($validator.TryValidate($mappings, 65534, [ref]$existing, [ref]$missing, [ref]$reason) -and
       $missing -eq 1 -and $existing -eq 3) 'One clone fits at the node lane boundary'
$reverse = RebuildCheck 'reverse' $connectors
Check (!$reverse.TryValidate($mappings, (65534 + $missing), [ref]$existing, [ref]$missing, [ref]$reason) -and
       $reason -eq 'reverse node lane index exhausted next=65535 missing=1') 'Reverse preflight includes forward clone reservations'
function CheckTemplate($expected, $case) {
    $resolvedSource = $resolvedTarget = [Activator]::CreateInstance($endpoint)
    $template = [Activator]::CreateInstance($connectorType)
    $reason = ''
    Check ($validator.TryResolveClone([ref]$mapping, [ref]$resolvedSource, [ref]$resolvedTarget, [ref]$template, [ref]$reason) -and
           $template.Entity.Index -eq $expected -and $resolvedSource.LaneIndex -eq 1 -and
           $resolvedTarget.LaneIndex -eq 2) $case
}
CheckTemplate 12 'Prefer source template before earlier target match'
$connectors[2] = Connector 12 4 5
CheckTemplate 11 'Use target template without a source match'
$connectors[1] = Connector 11 3 4
CheckTemplate 10 'Use first connector when neither side matches'
$connectors[0] = Connector 0 5 6
Check (!$validator.TryValidate($mappings, 0, [ref]$existing, [ref]$missing, [ref]$reason) -and
       $reason -eq 'forward missing clone template source=1 target=2') 'Reject missing clone template'
$targets[0] = RoadEndpoint
Check (!$validator.TryValidate($mappings, 0, [ref]$existing, [ref]$missing, [ref]$reason) -and
       $reason -eq 'forward missing endpoint source=1 target=2') 'Reject missing endpoint before template lookup'
$connectors[0] = Connector 10 1 2
$connectors[1] = Connector 11 1 2
Check ($validator.TryValidate($mappings, 65535, [ref]$existing, [ref]$missing, [ref]$reason) -and
       $existing -eq 2 -and $missing -eq 0) 'Existing keys count once and require no new endpoints or clones'

# An ECS structural change invalidates the split's source buffer. Check the compiled
# write order without creating a Unity world.
[void][Reflection.Assembly]::LoadFrom("$env:CSII_MANAGEDPATH\Colossal.Mono.Cecil.dll")
$module = [Colossal.Mono.Cecil.ModuleDefinition]::ReadModule($mod.Location)
try {
    $system = $module.GetType('PocketTurnLanes.Systems.Tool.SplitLaneConnectionFix.SplitLaneConnectionFixSystem')
    $writer = $system.Methods | Where-Object Name -eq 'WriteTrafficMappings'
    $calls = @($writer.Body.Instructions | Where-Object { $_.Operand -is [Colossal.Mono.Cecil.MethodReference] } |
        ForEach-Object { $_.Operand.Name })
    $create = [Array]::LastIndexOf($calls, 'CreateTrafficModifiedConnectionEntity')
    $refresh = [Array]::LastIndexOf($calls, 'GetModifiedLaneConnectionsBuffer')
    $clear = [Array]::IndexOf($calls, 'ClearBuffer')
    $publish = [Array]::LastIndexOf($calls, 'AddBufferElement')
    $retire = [Array]::IndexOf($calls, 'AddMarkerIfMissing')
    Check ($create -ge 0 -and $create -lt $refresh -and $refresh -lt $clear -and $clear -lt $publish -and $publish -lt $retire) `
        'Split writer reacquires the buffer after owner creation and retires old owners after publication'
} finally {
    $module.Dispose()
}

& "$PSScriptRoot\Localization.ps1" -Mod $mod
