using System;
using System.Collections.Generic;
using System.Diagnostics;
using BepInEx;

namespace DuskersAPI
{
    /// <summary>Resources owned by one plugin. Register from Awake or Start.</summary>
    public sealed partial class ModContext : IDisposable
    {
        private readonly List<IDisposable> resources = new List<IDisposable>();
        private readonly List<string> content = new List<string>();
        private readonly List<string> subscriptions = new List<string>();
        private Action<ModContext> initialize;
        private Action<ModContext> shutdown;
        private volatile bool disposed;
        internal readonly BaseUnityPlugin Plugin;
        public string Id { get; }
        public string Author { get; }
        public string Description { get; }
        public bool IsDisposed => disposed;
        public bool IsStarted { get; private set; }
        public int RegistrationCount => resources.Count;
        public string[] RegisteredContent => content.ToArray();
        public string[] Subscriptions => subscriptions.ToArray();

        internal void RecordContent(string name, int change)
        {
            if (change > 0) content.Add(name);
            else content.Remove(name);
        }

        internal void RecordSubscription(string name, bool add)
        {
            if (add) subscriptions.Add(name);
            else subscriptions.Remove(name);
        }
        public long Calls { get; private set; }
        public int Errors { get; private set; }
        public string LastError { get; private set; }
        private long ticks;
        public double HandlerMilliseconds => ticks * 1000.0 / Stopwatch.Frequency;

        internal ModContext(BaseUnityPlugin plugin, string author, string description,
            Action<ModContext> start, Action<ModContext> stop)
        {
            Plugin = plugin;
            Id = plugin.Info.Metadata.GUID;
            Author = author ?? "";
            Description = description ?? "";
            initialize = start;
            shutdown = stop;
        }

        internal void Start()
        {
            if (disposed || IsStarted) return;
            IsStarted = true;
            var start = initialize;
            initialize = null;
            if (start != null && !Invoke("initialize", start, this)) Dispose();
        }

        internal void Check()
        {
            if (disposed) throw new ObjectDisposedException(Id);
            if (Api.IsReady) GameThread.Require();
        }

        /// <summary>Dispose the resource in reverse registration order on shutdown.</summary>
        public T Own<T>(T resource) where T : IDisposable
        {
            Check();
            if (resource == null) throw new ArgumentNullException(nameof(resource));
            resources.Add(resource);
            return resource;
        }

        public IDisposable OnDispose(Action release)
        {
            if (release == null) throw new ArgumentNullException(nameof(release));
            return Own(new Lease(this, release));
        }

        private sealed class Lease : IDisposable
        {
            private readonly ModContext owner;
            private Action release;

            internal Lease(ModContext owner, Action release)
            {
                this.owner = owner;
                this.release = release;
            }

            public void Dispose()
            {
                var action = release;
                if (action == null) return;
                release = null;
                if (!owner.disposed) owner.resources.Remove(this);
                action();
            }
        }

        public IDisposable Command(string name, string description, string example,
            Action<CommandContext> handler, Func<MissionSnapshot, bool> availableWhen = null)
        {
            Check();
            var registration = Terminal.Register(Id, name, description, example, handler, availableWhen);
            return OnDispose(registration.Dispose);
        }

        public ModStorage Storage(SaveScope scope)
        {
            Check();
            return ModStorage.Open(Id, scope);
        }

        /// <summary>Thread-safe. The returned handle cancels a task that has yet to start.</summary>
        public IDisposable Post(Action action) => GameThread.Enqueue(this, action);

        internal bool Invoke<T>(string name, Action<T> handler, T value)
        {
            long begin = Api.MeasureHandlers ? Stopwatch.GetTimestamp() : 0;
            Calls++;
            try
            {
                handler(value);
                return true;
            }
            catch (Exception error)
            {
                Report(name, error);
                return false;
            }
            finally
            {
                if (begin != 0) ticks += Stopwatch.GetTimestamp() - begin;
                if (Api.TraceEvents) Api.Trace(Id, name);
            }
        }

        internal void Report(string name, Exception error)
        {
            Errors++;
            LastError = name + " — " + error.Message;
            Api.Report(Id, name, error);
        }

        public void Dispose()
        {
            if (disposed) return;
            Check();
            disposed = true;
            Mods.Remove(this);
            if (IsStarted && shutdown != null) Invoke("shutdown", shutdown, this);
            initialize = shutdown = null;
            for (int i = resources.Count - 1; i >= 0; i--)
            {
                try { resources[i].Dispose(); }
                catch (Exception error) { Report("cleanup", error); }
            }
            resources.Clear();
        }
    }

    public static class Mods
    {
        private static readonly List<ModContext> registered = new List<ModContext>();
        public static ModContext[] Registered => registered.ToArray();

        public static ModContext Find(string id)
        {
            for (int i = 0; i < registered.Count; i++)
                if (registered[i].Id == id) return registered[i];
            return null;
        }

        public static ModContext Register(BaseUnityPlugin plugin, string author = null, string description = null,
            Action<ModContext> start = null, Action<ModContext> stop = null)
        {
            if (Api.IsReady) GameThread.Require();
            if (!Api.Accepting) throw new InvalidOperationException("DuskersAPI is not accepting plugins.");
            if (plugin == null) throw new ArgumentNullException(nameof(plugin));
            var context = new ModContext(plugin, author, description, start, stop);
            if (Find(context.Id) != null) throw new InvalidOperationException("Already registered " + context.Id);
            registered.Add(context);
            if (Api.IsReady) context.Start();
            return context;
        }

        internal static void Remove(ModContext context) => registered.Remove(context);

        internal static void RemoveDestroyed()
        {
            for (int i = registered.Count - 1; i >= 0; i--)
                if (i < registered.Count && registered[i].Plugin == null) registered[i].Dispose();
        }

        internal static void Shutdown()
        {
            while (registered.Count != 0) registered[registered.Count - 1].Dispose();
        }
    }
}
