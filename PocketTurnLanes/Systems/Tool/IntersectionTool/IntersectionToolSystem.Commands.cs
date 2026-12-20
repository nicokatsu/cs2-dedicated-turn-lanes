using System;
using Game.Tools;
using Unity.Entities;
using Unity.Jobs;
using static PocketTurnLanes.Systems.Tool.IntersectionTool.IntersectionToolLifecycle;

namespace PocketTurnLanes.Systems.Tool.IntersectionTool
{
    public partial class IntersectionToolSystem
    {
        internal void RequestToggleTool()
        {
            QueuePendingToolCommand(m_Lifecycle.ToggleCommand, "ui toggle");
        }

        private bool SetToolEnabled(bool enabled)
        {
            if (!m_Lifecycle.SetEnabled(enabled))
            {
                return false;
            }

            ToolEnabledChanged?.Invoke(enabled);
            return true;
        }

        private void ToolChanged(ToolBaseSystem system)
        {
            if (system != this && IsToolEnabled)
            {
                string activeToolId = system?.toolID ?? "<null>";
                string reason = $"active tool changed to {activeToolId}";
                QueuePendingToolCommand(PendingToolCommand.Disable, reason, false, true);
                Mod.LogEssential($"[IntersectionTool] Deferred cleanup because active tool changed to {activeToolId}; cleanup will run during tool update cleanup runner. {GetToolExitSnapshot()}");
            }
        }

        private void SetVanillaMutationSystemsEnabled(bool enabled)
        {
            if (m_ValidationSystem != null)
            {
                m_ValidationSystem.Enabled = enabled;
            }

            if (m_NodeReductionSystem != null)
            {
                m_NodeReductionSystem.Enabled = enabled;
            }
        }

        private void EnsureVanillaMutationSystemsDisabled()
        {
            bool validationWasEnabled = m_ValidationSystem != null && m_ValidationSystem.Enabled;
            bool nodeReductionWasEnabled = m_NodeReductionSystem != null && m_NodeReductionSystem.Enabled;
            if (!validationWasEnabled && !nodeReductionWasEnabled)
            {
                return;
            }

            SetVanillaMutationSystemsEnabled(false);
            Mod.LogEssential($"[IntersectionTool] Vanilla mutation systems were enabled while the tool was active; disabled again to keep split/replacement previews isolated validationWasEnabled={validationWasEnabled} nodeReductionWasEnabled={nodeReductionWasEnabled}.");
        }

        private void EnableTool()
        {
            m_ToolSystem.activeTool = this;
            if (SetToolEnabled(true))
            {
                SetVanillaMutationSystemsEnabled(false);
                Mod.LogEssential("[IntersectionTool] Enabled.");
                m_SplitLaneConnectionFixSystem?.LogLaneWarnings();
            }
        }

        private JobHandle DisableTool(JobHandle inputDeps, string reason)
        {
            return DisableTool(inputDeps, reason, true, false);
        }

        private JobHandle DisableTool(
            JobHandle inputDeps,
            string reason,
            bool switchToDefaultTool,
            bool deferredFromToolChanged)
        {
            bool wasEnabled = IsToolEnabled;
            JobHandle result = ClearDefinitionsAndResetForToolExit(inputDeps, reason, switchToDefaultTool, out string cleanupDetail);
            if (wasEnabled)
            {
                string prefix = deferredFromToolChanged
                    ? "Disabled after deferred active-tool cleanup"
                    : "Disabled";
                Mod.LogEssential($"[IntersectionTool] {prefix}. deferredFromToolChanged={deferredFromToolChanged} {cleanupDetail}");
            }

            return result;
        }

        private void QueuePendingToolCommand(PendingToolCommand command, string reason)
        {
            QueuePendingToolCommand(command, reason, command == PendingToolCommand.Disable, false);
        }

        private void QueuePendingToolCommand(
            PendingToolCommand command,
            string reason,
            bool switchToDefaultTool,
            bool deferredFromToolChanged)
        {
            if (command == PendingToolCommand.None)
            {
                return;
            }

            PendingToolCommandState pending = PendingToolCommandState.Create(
                command,
                reason,
                switchToDefaultTool,
                deferredFromToolChanged,
                m_ToolSystem?.activeTool?.toolID ?? "<null>");
            m_Lifecycle.Queue(pending);
            Mod.LogDiagnostic($"[IntersectionTool] Queued tool command command={command} reason={reason} switchToDefaultTool={switchToDefaultTool} deferredFromToolChanged={deferredFromToolChanged} isEnabled={IsToolEnabled} activeTool={pending.QueuedActiveToolOrDefault} {GetToolExitSnapshot()}.");
        }

        private bool ProcessPendingToolCommand(ref JobHandle result)
        {
            if (!m_Lifecycle.TryTake(out PendingToolCommandState pendingCommand))
            {
                return false;
            }

            Mod.LogDiagnostic($"[IntersectionTool] Processing queued tool command command={pendingCommand.Command} reason={pendingCommand.ProcessingReason} switchToDefaultTool={pendingCommand.SwitchToDefaultTool} deferredFromToolChanged={pendingCommand.DeferredFromToolChanged} queuedActiveTool={pendingCommand.QueuedActiveToolOrDefault} currentActiveTool={m_ToolSystem?.activeTool?.toolID ?? "<null>"} isEnabled={IsToolEnabled} {GetToolExitSnapshot()}.");

            if (pendingCommand.Command == PendingToolCommand.Enable)
            {
                EnableTool();
                return false;
            }

            result = DisableTool(
                result,
                pendingCommand.ProcessingReason,
                pendingCommand.SwitchToDefaultTool,
                pendingCommand.DeferredFromToolChanged);
            return true;
        }

        internal void ProcessDeferredToolChangedCleanupFromToolUpdate()
        {
            if (!m_Lifecycle.TryTakeDeferredDisable(out PendingToolCommandState pendingCommand))
            {
                return;
            }

            Mod.LogDiagnostic($"[IntersectionTool] Processing deferred active-tool cleanup from tool update cleanup runner reason={pendingCommand.ProcessingReason} queuedActiveTool={pendingCommand.QueuedActiveToolOrDefault} currentActiveTool={m_ToolSystem?.activeTool?.toolID ?? "<null>"} isEnabled={IsToolEnabled} {GetToolExitSnapshot()}.");

            JobHandle result = m_LastToolUpdateJobHandle;
            try
            {
                result = DisableTool(
                    result,
                    pendingCommand.ProcessingReason,
                    pendingCommand.SwitchToDefaultTool,
                    true);
                result.Complete();
                TrackToolUpdateJobHandle(result);
            }
            catch (Exception ex)
            {
                TrackToolUpdateJobHandle(result);
                string forcedDetail = ResetToolStateForExitWithoutDefinitionDestroy(
                    $"{pendingCommand.ProcessingReason}; deferred cleanup failure",
                    pendingCommand.SwitchToDefaultTool);
                Mod.LogException(ex, $"[IntersectionTool] Failed during deferred active-tool cleanup from tool update cleanup runner; forced tool state disabled. queuedActiveTool={pendingCommand.QueuedActiveToolOrDefault} currentActiveTool={m_ToolSystem?.activeTool?.toolID ?? "<null>"} {forcedDetail}");
            }
        }

        private JobHandle ClearDefinitionsAndResetForToolExit(
            JobHandle inputDeps, string reason, bool switchToDefaultTool, out string detail)
        {
            return ResetForToolExit(inputDeps, reason, switchToDefaultTool, destroyDefinitions: true, out detail);
        }

        private string ResetToolStateForExitWithoutDefinitionDestroy(string reason, bool switchToDefaultTool)
        {
            ResetForToolExit(default, reason, switchToDefaultTool, destroyDefinitions: false, out string detail);
            return detail;
        }

        private JobHandle ResetForToolExit(
            JobHandle result, string reason, bool switchToDefaultTool, bool destroyDefinitions, out string detail)
        {
            Entity previousHover = m_HoveredIntersection;
            Entity previousPreview = m_PreviewIntersection;
            Entity previousPreviewEdge = m_PreviewEdge;
            int previousPreviewEdges = m_PreviewEdgeCount;
            bool hadPreviewState = HasPreviewState();
            bool wasEnabled = IsToolEnabled;
            int definitionCountBefore = CalculateEntityCountSafe(m_DefinitionQuery);
            int replacementDefinitionCountBefore = CalculateEntityCountSafe(m_ReplacementPreviewDefinitionQuery);

            applyMode = ApplyMode.Clear;
            if (destroyDefinitions)
            {
                result = DestroyToolDefinitions(result);
            }
            else
            {
                // World disposal and failed deferred cleanup cannot create a ToolOutputBarrier buffer.
                m_Lifecycle.ClearPending();
                m_ClearSplitDefinitions = false;
            }

            UpdateHoveredIntersection(Entity.Null);
            m_OverlaySystem?.Clear();
            ResetPreviewState();

            bool toolStateChanged = SetToolEnabled(false);
            bool switchedToDefaultTool = false;
            if (switchToDefaultTool &&
                m_ToolSystem != null &&
                m_ToolSystem.activeTool == this)
            {
                m_ToolSystem.activeTool = m_DefaultToolSystem;
                switchedToDefaultTool = true;
            }

            SetVanillaMutationSystemsEnabled(true);

            detail = $"reason={reason} wasEnabled={wasEnabled} toolStateChanged={toolStateChanged} switchedToDefaultTool={switchedToDefaultTool} hadPreviewState={hadPreviewState} definitionCountBefore={definitionCountBefore} replacementPreviewDefinitionCountBefore={replacementDefinitionCountBefore} previousHover={FormatEntity(previousHover)} previousPreview={FormatEntity(previousPreview)} previousPreviewEdge={FormatEntity(previousPreviewEdge)} previousPreviewEdges={previousPreviewEdges}";
            return result;
        }

        private string GetToolExitSnapshot()
        {
            int definitionCount = CalculateEntityCountSafe(m_DefinitionQuery);
            int replacementDefinitionCount = CalculateEntityCountSafe(m_ReplacementPreviewDefinitionQuery);
            return $"hadPreviewState={HasPreviewState()} definitions={definitionCount} replacementPreviewDefinitions={replacementDefinitionCount} hovered={FormatEntity(m_HoveredIntersection)} previewNode={FormatEntity(m_PreviewIntersection)} previewEdge={FormatEntity(m_PreviewEdge)} previewEdges={m_PreviewEdgeCount}";
        }
    }
}
