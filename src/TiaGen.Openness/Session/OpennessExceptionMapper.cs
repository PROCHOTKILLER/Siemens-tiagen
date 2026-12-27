using System;
using System.Collections.Generic;
using Siemens.Engineering;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Session
{
    public static class OpennessExceptionMapper
    {
        public static DiagnosticIssue Map(Exception ex, string contextPath = null)
        {
            if (ex is ToolException toolEx)
            {
                return new DiagnosticIssue
                {
                    Code = toolEx.Code,
                    Severity = DiagnosticSeverity.Error,
                    Message = toolEx.Message,
                    Path = toolEx.Path ?? contextPath
                };
            }
            if (ex is EngineeringSecurityException secEx)
            {
                return Build("TIA_AUTH_001", secEx, contextPath);
            }
            if (ex is EngineeringObjectDisposedException dispEx)
            {
                return Build("TIA_OBJ_DISPOSED", dispEx, contextPath);
            }
            if (ex is EngineeringNotSupportedException nsEx)
            {
                return Build("TIA_NOT_SUPPORTED", nsEx, contextPath);
            }
            if (ex is EngineeringTargetInvocationException tiEx)
            {
                return Build("TIA_TARGET_INVOCATION", tiEx, contextPath);
            }
            if (ex is EngineeringException engEx)
            {
                return Build("TIA_RECOVERABLE", engEx, contextPath);
            }
            if (ex is NonRecoverableException fatalEx)
            {
                return new DiagnosticIssue
                {
                    Code = "TIA_FATAL_001",
                    Severity = DiagnosticSeverity.Error,
                    Message = TextFormat.Format(OpennessText.Session_NonRecoverable, fatalEx.Message),
                    Path = contextPath,
                    Details = DescribeChain(fatalEx)
                };
            }

            return new DiagnosticIssue
            {
                Code = "TIA_UNEXPECTED",
                Severity = DiagnosticSeverity.Error,
                Message = ex.Message,
                Path = contextPath,
                Details = new List<string> { ex.GetType().FullName }
            };
        }

        // [INTENT AND RATIONALE] The mapper reads DetailMessageData only from EngineeringException; here the exception chain is reported.
        private static List<string> DescribeChain(Exception ex)
        {
            var details = new List<string> { $"{ex.GetType().FullName} (HRESULT 0x{ex.HResult:X8})" };
            for (Exception inner = ex.InnerException; inner != null; inner = inner.InnerException)
                details.Add($"{inner.GetType().FullName}: {inner.Message}");
            return details;
        }

        private static DiagnosticIssue Build(string code, EngineeringException ex, string contextPath)
        {
            var details = new List<string>();
            if (ex.DetailMessageData != null)
            {
                foreach (ExceptionMessageData item in ex.DetailMessageData)
                {
                    if (!string.IsNullOrWhiteSpace(item.Text))
                        details.Add(item.Text);
                }
            }

            return new DiagnosticIssue
            {
                Code = code,
                Severity = DiagnosticSeverity.Error,
                Message = ex.MessageData.Text ?? ex.Message,
                Path = contextPath,
                Details = details
            };
        }
    }
}
