using System;
using System.Collections.Generic;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.Settings;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;
using TiaGen.Core.Runtime;

namespace TiaGen.Openness.Session
{
    /// <summary>One connection to TIA Portal: an instance started here, or a running one that was attached to.</summary>
    public sealed class TiaSession : IDisposable
    {
        private readonly object _eventLock = new object();
        private bool _previousSearchInProject;
        private bool _searchSettingTouched;
        private bool _disposed;

        public TiaPortal Portal { get; }
        public bool IsAttached { get; }
        public List<string> Notifications { get; } = new List<string>();

        private TiaSession(TiaPortal portal, bool isAttached, bool disableGlobalSearch)
        {
            Portal = portal ?? throw new ArgumentNullException(nameof(portal));
            IsAttached = isAttached;
            Portal.Confirmation += OnConfirmation;
            Portal.Notification += OnNotification;
            Portal.Disposed += OnPortalDisposed;

            if (disableGlobalSearch)
            {
                TrySetSearchInProject(false);
            }
        }

        /// <param name="attach">Use a running instance instead of starting one.</param>
        /// <param name="requestedFile">Project or library of the command; selects the instance when several are running.</param>
        public static TiaSession Open(bool attach, string requestedFile, bool withUi = false, bool disableGlobalSearch = true)
        {
            if (attach)
                return new TiaSession(FindRunning(requestedFile).Attach(), isAttached: true, disableGlobalSearch: disableGlobalSearch);

            var mode = withUi ? TiaPortalMode.WithUserInterface : TiaPortalMode.WithoutUserInterface;
            return new TiaSession(new TiaPortal(mode), isAttached: false, disableGlobalSearch: disableGlobalSearch);
        }

        private static TiaPortalProcess FindRunning(string requestedFile)
        {
            var processes = new List<TiaPortalProcess>();
            foreach (TiaPortalProcess process in TiaPortal.GetProcesses())
                processes.Add(process);

            List<string> openProjects = processes.Select(p => p.ProjectPath?.FullName).ToList();
            return processes[AttachTargetSelector.Select(openProjects, requestedFile)];
        }

        private void TrySetSearchInProject(bool value)
        {
            try
            {
                TiaPortalSettingsFolder general = Portal.SettingsFolders.Find("General");
                TiaPortalSetting setting = general?.Settings.Find("SearchInProject");
                if (setting != null && setting.Value is bool current)
                {
                    if (!_searchSettingTouched)
                    {
                        _previousSearchInProject = current;
                        _searchSettingTouched = true;
                    }
                    if (current != value)
                        setting.Value = value;
                }
            }
            catch (Exception ex)
            {
                // [ERROR HANDLING AND EDGE CASES] Only speed depends on this setting, so the command goes on.
                AddNotification(TextFormat.Format(OpennessText.Session_SearchInProjectNotSet, value, ex.Message));
            }
        }

        private void OnNotification(object sender, NotificationEventArgs e)
        {
            AddNotification($"[Notification] {e.Caption}: {e.Text}");
            e.IsHandled = true;
        }

        /// <summary>
        /// Answers a TIA Portal question without a user. Nobody confirmed it, so the answer that changes least is chosen
        /// and recorded: No, then Cancel. Ok and Yes are used only when the question offers no way to decline.
        /// </summary>
        private void OnConfirmation(object sender, ConfirmationEventArgs e)
        {
            ConfirmationResult answer;
            if (Offers(e, ConfirmationChoices.No)) answer = ConfirmationResult.No;
            else if (Offers(e, ConfirmationChoices.Cancel)) answer = ConfirmationResult.Cancel;
            else if (Offers(e, ConfirmationChoices.Ok)) answer = ConfirmationResult.Ok;
            else if (Offers(e, ConfirmationChoices.Yes)) answer = ConfirmationResult.Yes;
            else answer = ConfirmationResult.Cancel;

            AddNotification(TextFormat.Format(OpennessText.Session_ConfirmationAnswered, e.Caption, e.Text, answer, e.Choices));
            e.Result = answer;
            e.IsHandled = true;
        }

        private static bool Offers(ConfirmationEventArgs e, ConfirmationChoices choice) => (e.Choices & choice) == choice;

        private void OnPortalDisposed(object sender, EventArgs e) => AddNotification(OpennessText.Session_PortalDisposed);

        private void AddNotification(string text)
        {
            lock (_eventLock)
            {
                Notifications.Add(text);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            // [ERROR HANDLING AND EDGE CASES] The result of the command is already known here, and TIA Portal may be gone after a fatal error.
            try
            {
                if (_searchSettingTouched)
                    TrySetSearchInProject(_previousSearchInProject);
            }
            catch (Exception) { }

            try
            {
                Portal.Confirmation -= OnConfirmation;
                Portal.Notification -= OnNotification;
                Portal.Disposed -= OnPortalDisposed;
                Portal.Dispose();
            }
            catch (Exception) { }
        }
    }
}
