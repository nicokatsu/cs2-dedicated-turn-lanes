namespace PocketTurnLanes.Systems.Tool.IntersectionTool
{
    // One pending command per tool. A later request supersedes the previous one.
    internal sealed class IntersectionToolLifecycle
    {
        internal enum PendingToolCommand
        {
            None,
            Enable,
            Disable
        }

        internal struct PendingToolCommandState
        {
            public PendingToolCommand Command;
            public string Reason;
            public bool SwitchToDefaultTool;
            public bool DeferredFromToolChanged;
            public string QueuedActiveTool;

            public bool IsEmpty => Command == PendingToolCommand.None;

            public string ProcessingReason => string.IsNullOrEmpty(Reason)
                ? "tool disabled"
                : Reason;

            public string QueuedActiveToolOrDefault => string.IsNullOrEmpty(QueuedActiveTool)
                ? "<null>"
                : QueuedActiveTool;

            public static PendingToolCommandState Create(
                PendingToolCommand command,
                string reason,
                bool switchToDefaultTool,
                bool deferredFromToolChanged,
                string queuedActiveTool)
            {
                return new PendingToolCommandState
                {
                    Command = command,
                    Reason = reason,
                    SwitchToDefaultTool = switchToDefaultTool,
                    DeferredFromToolChanged = deferredFromToolChanged,
                    QueuedActiveTool = queuedActiveTool
                };
            }
        }

        private PendingToolCommandState m_Pending;

        public bool IsEnabled { get; private set; }
        public bool IsEntrySelected => IsEnabled || m_Pending.Command == PendingToolCommand.Enable;
        public PendingToolCommand ToggleCommand => IsEnabled ? PendingToolCommand.Disable : PendingToolCommand.Enable;

        public bool SetEnabled(bool enabled)
        {
            if (IsEnabled == enabled)
            {
                return false;
            }

            IsEnabled = enabled;
            return true;
        }

        public void Queue(PendingToolCommandState command)
        {
            if (!command.IsEmpty)
            {
                m_Pending = command;
            }
        }

        public void ClearPending() => m_Pending = default;

        public bool TryTake(out PendingToolCommandState command)
        {
            command = m_Pending;
            ClearPending();
            return !command.IsEmpty;
        }

        public bool TryTakeDeferredDisable(out PendingToolCommandState command)
        {
            if (m_Pending.Command == PendingToolCommand.Disable && m_Pending.DeferredFromToolChanged)
            {
                return TryTake(out command);
            }

            command = default;
            return false;
        }
    }
}
