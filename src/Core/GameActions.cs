using System;
using System.Collections.Generic;

namespace DuskersAPI
{
    public enum ActionStatus { Success, Invalid, Unavailable, Stale, Cancelled, Failed }

    public sealed class ActionResult
    {
        public ActionStatus Status { get; }
        public bool Succeeded => Status == ActionStatus.Success;
        public string Reason { get; }
        public static readonly ActionResult Success = new ActionResult(ActionStatus.Success, "");

        private ActionResult(ActionStatus status, string reason)
        {
            Status = status;
            Reason = reason;
        }

        public static ActionResult Reject(string reason, ActionStatus status = ActionStatus.Invalid)
        {
            if (status == ActionStatus.Success) throw new ArgumentException("Expected a failure status.");
            return new ActionResult(status, reason ?? "");
        }

        public override string ToString() => Succeeded ? "Success" : Status + " — " + Reason;
    }

    public class Cancellable
    {
        public bool IsCancelled { get; private set; }
        public string Reason { get; private set; }

        /// <summary>First cancellation wins. Later handlers can inspect the reason.</summary>
        public void Cancel(string reason)
        {
            if (IsCancelled) return;
            Reason = string.IsNullOrEmpty(reason) ? "Cancelled by a plugin." : reason;
            IsCancelled = true;
        }
    }

    public sealed class ActionRequest : Cancellable
    {
        public string Name { get; }
        public object Target { get; }
        public ActionResult Result { get; internal set; }
        internal ActionRequest(string name, object target) { Name = name; Target = target; }
    }

    public static class GameActions
    {
        private static readonly HashSet<string> running = new HashSet<string>(StringComparer.Ordinal);
        public static GameEvent<ActionRequest> Before { get; } = new GameEvent<ActionRequest>("action.before");
        public static GameEvent<ActionRequest> After { get; } = new GameEvent<ActionRequest>("action.after");

        /// <summary>Run synchronously after readiness. Validate the target inside the callback, after interception.</summary>
        public static ActionResult Run(string name, object target, Func<ActionResult> action)
        {
            if (string.IsNullOrEmpty(name) || action == null) return ActionResult.Reject("Supply a name and action.");
            if (!GameThread.IsCurrent || !Api.IsReady)
                return ActionResult.Reject("Use the main thread after API startup.", ActionStatus.Unavailable);
            if (!running.Add(name))
                return ActionResult.Reject("Recursive action " + name + ".", ActionStatus.Unavailable);
            try { return Dispatch(name, target, action); }
            finally { running.Remove(name); }
        }

        private static ActionResult Dispatch(string name, object target, Func<ActionResult> action)
        {
            var request = new ActionRequest(name, target);
            Before.Raise(request);
            try
            {
                request.Result = request.IsCancelled
                    ? ActionResult.Reject(request.Reason, ActionStatus.Cancelled)
                    : action() ?? ActionResult.Reject("Missing action result.", ActionStatus.Failed);
            }
            catch (Exception error)
            {
                request.Result = ActionResult.Reject(error.Message, ActionStatus.Failed);
                Api.Report(Plugin.PluginId, name, error);
            }
            After.Raise(request);
            return request.Result;
        }
    }
}
