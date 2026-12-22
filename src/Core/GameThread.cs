using System;
using System.Collections.Generic;
using System.Threading;

namespace DuskersAPI
{
    public static class GameThread
    {
        private static readonly Queue<Work> queue = new Queue<Work>();
        private static volatile Thread thread;
        private static volatile bool pending;

        public static bool IsCurrent => Thread.CurrentThread == thread;

        public static void Require()
        {
            if (!IsCurrent) throw new InvalidOperationException("Use the Unity thread after DuskersAPI is ready.");
        }

        private sealed class Work : IDisposable
        {
            internal readonly ModContext Owner;
            private Action action;
            internal Work(ModContext owner, Action run) { Owner = owner; action = run; }
            public void Dispose() => Interlocked.Exchange(ref action, null);
            internal void Run()
            {
                var run = Interlocked.Exchange(ref action, null);
                if (run != null && !Owner.IsDisposed) Owner.Invoke("posted task", Invoke, run);
            }
            private static readonly Action<Action> Invoke = action => action();
        }

        internal static IDisposable Enqueue(ModContext owner, Action action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            lock (queue)
            {
                if (owner.IsDisposed || !Api.Accepting) throw new ObjectDisposedException(owner.Id);
                var task = new Work(owner, action);
                queue.Enqueue(task);
                pending = true;
                return task;
            }
        }

        internal static void Start() => thread = Thread.CurrentThread;

        internal static void Update()
        {
            if (!pending) return;
            int count;
            lock (queue) count = Math.Min(128, queue.Count);
            while (count-- > 0)
            {
                Work work;
                lock (queue)
                {
                    if (queue.Count == 0) return;
                    work = queue.Dequeue();
                    pending = queue.Count != 0;
                }
                work.Run();
            }
        }

        internal static void Shutdown()
        {
            lock (queue)
            {
                while (queue.Count != 0) queue.Dequeue().Dispose();
                pending = false;
                thread = null;
            }
        }
    }
}
