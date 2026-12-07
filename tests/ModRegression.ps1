# Runs the lane suite and checks system-independent tool and Traffic behavior without opening a city.
param([string]$AssemblyPath = "$env:CSII_LOCALMODSPATH\DedicatedTurnLanesDev\DedicatedTurnLanesDev.dll")
. "$PSScriptRoot\CarLaneAccess.ps1" -AssemblyPath $AssemblyPath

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
