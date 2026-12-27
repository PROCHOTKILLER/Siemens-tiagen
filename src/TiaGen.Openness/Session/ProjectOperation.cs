using System;
using System.IO;
using System.Reflection;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Session
{
    /// <summary>
    /// Common frame of the Openness commands: file check, session start, mapping of exceptions to diagnostics,
    /// closing the project and reporting what TIA Portal said on the way.
    /// </summary>
    internal static class ProjectOperation
    {
        /// <summary>Runs a command on an existing project. The body sets Ok = false and an exit code when it finds a problem.</summary>
        public static ToolResult Run(
            string command,
            string projectPath,
            bool attach,
            Action<TiaSession, ProjectHandle, ToolResult> body,
            bool withUi = false)
        {
            string file = Path.GetFullPath(projectPath);
            return RunInSession(command, file, OpennessText.Session_ProjectFileNotFound, attach, (session, result) =>
            {
                ProjectHandle handle = ProjectHandle.Open(session, file);
                try
                {
                    body(session, handle, result);
                }
                finally
                {
                    handle.CloseIfOpenedHere(result);
                }
            }, withUi);
        }

        /// <summary>Runs a command that needs TIA Portal but opens its own file.</summary>
        /// <param name="requiredFile">File that must exist, or null when the command creates it.</param>
        public static ToolResult RunInSession(
            string command,
            string requiredFile,
            string notFoundFormat,
            bool attach,
            Action<TiaSession, ToolResult> body,
            bool withUi = false,
            bool disableGlobalSearch = true,
            string attachTarget = null)
        {
            var result = new ToolResult { Command = command, Ok = true, ExitCode = 0 };
            if (requiredFile != null && !File.Exists(requiredFile))
            {
                Fail(result, new DiagnosticIssue
                {
                    Code = "FILE_NOT_FOUND",
                    Severity = DiagnosticSeverity.Error,
                    Message = TextFormat.Format(notFoundFormat, requiredFile),
                    Path = requiredFile
                });
                return result;
            }

            string context = requiredFile ?? command;
            try
            {
                using (TiaSession session = TiaSession.Open(attach, requiredFile ?? attachTarget, withUi, disableGlobalSearch))
                {
                    try
                    {
                        body(session, result);
                    }
                    catch (Exception ex)
                    {
                        // [WARNINGS AND CONSEQUENCES] Mapped while the session is alive: the exception details belong to TIA Portal objects.
                        Fail(result, OpennessExceptionMapper.Map(Unwrap(ex), context));
                    }
                    if (session.Notifications.Count > 0)
                        result.Data["notifications"] = session.Notifications;
                }
            }
            catch (Exception ex)
            {
                Fail(result, OpennessExceptionMapper.Map(Unwrap(ex), context));
            }
            return result;
        }

        private static void Fail(ToolResult result, DiagnosticIssue issue)
        {
            result.Diagnostics.Add(issue);
            result.Ok = false;
            result.ExitCode = 1;
        }

        private static Exception Unwrap(Exception ex)
        {
            while (ex is TargetInvocationException && ex.InnerException != null)
                ex = ex.InnerException;
            return ex;
        }
    }
}
