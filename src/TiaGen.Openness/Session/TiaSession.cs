using System;
using System.Collections.Generic;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.Settings;

namespace TiaGen.Openness.Session
{
    public sealed class TiaSession : IDisposable
    {
        private readonly object _eventLock = new object();
        private bool _previousSearchInProject;
        private bool _searchSettingTouched;
        private bool _disposed;

        public TiaPortal Portal { get; }
        public List<string> Notifications { get; } = new List<string>();

        private TiaSession(TiaPortal portal, bool disableGlobalSearch)
        {
            Portal = portal ?? throw new ArgumentNullException(nameof(portal));
            Portal.Confirmation += OnConfirmation;
            Portal.Notification += OnNotification;
            Portal.Disposed += OnPortalDisposed;

            if (disableGlobalSearch)
            {
                TrySetSearchInProject(false);
            }
        }

        public static TiaSession StartNew(bool withUi, bool disableGlobalSearch = true)
        {
            var mode = withUi ? TiaPortalMode.WithUserInterface : TiaPortalMode.WithoutUserInterface;
            return new TiaSession(new TiaPortal(mode), disableGlobalSearch);
        }

        public static TiaSession AttachFirstRunning(bool disableGlobalSearch = true)
        {
            var processes = TiaPortal.GetProcesses();
            if (processes == null || processes.Count == 0)
                throw new InvalidOperationException("No running TIA Portal instance found to attach.");

            return new TiaSession(processes[0].Attach(), disableGlobalSearch);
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
            catch
            {
                // Non-critical optimization
            }
        }

        private void OnNotification(object sender, NotificationEventArgs e)
        {
            lock (_eventLock)
            {
                Notifications.Add($"[Notification] {e.Caption}: {e.Text}");
                e.IsHandled = true;
            }
        }

        private void OnConfirmation(object sender, ConfirmationEventArgs e)
        {
            lock (_eventLock)
            {
                Notifications.Add($"[Confirmation] {e.Caption}: {e.Text}");
                // Pick a safe non-blocking choice permitted by e.Choices
                if ((e.Choices & ConfirmationChoices.Yes) == ConfirmationChoices.Yes)
                    e.Result = ConfirmationResult.Yes;
                else if ((e.Choices & ConfirmationChoices.Ok) == ConfirmationChoices.Ok)
                    e.Result = ConfirmationResult.Ok;
                else if ((e.Choices & ConfirmationChoices.No) == ConfirmationChoices.No)
                    e.Result = ConfirmationResult.No;
                else
                    e.Result = ConfirmationResult.Cancel;

                e.IsHandled = true;
            }
        }

        private void OnPortalDisposed(object sender, EventArgs e)
        {
            lock (_eventLock)
            {
                Notifications.Add("[Disposed] TIA Portal instance closed.");
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            try
            {
                if (_searchSettingTouched)
                    TrySetSearchInProject(_previousSearchInProject);
            }
            catch { }

            try
            {
                Portal.Confirmation -= OnConfirmation;
                Portal.Notification -= OnNotification;
                Portal.Disposed -= OnPortalDisposed;
                Portal.Dispose();
            }
            catch { }
        }
    }
}
