using System;

namespace DuskersAPI
{
    /// <summary>Higher priority runs first. Equal priorities preserve registration order.</summary>
    public sealed class GameEvent<T>
    {
        private sealed class Listener
        {
            internal Action<T> Handler;
            internal ModContext Owner;
            internal int Priority;
        }

        private Listener[] listeners = new Listener[0];
        public string Name { get; }
        public int Count => listeners.Length;

        internal GameEvent(string name) { Name = name; }

        public IDisposable Subscribe(ModContext owner, Action<T> handler, int priority = 0)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            owner.Check();
            var item = new Listener { Owner = owner, Handler = handler, Priority = priority };
            int index = 0;
            while (index < listeners.Length && listeners[index].Priority >= priority) index++;
            var next = new Listener[listeners.Length + 1];
            Array.Copy(listeners, next, index);
            next[index] = item;
            Array.Copy(listeners, index, next, index + 1, listeners.Length - index);
            listeners = next;
            owner.RecordSubscription(Name, true);
            return owner.OnDispose(() => Remove(item));
        }

        private void Remove(Listener item)
        {
            int index = Array.IndexOf(listeners, item);
            if (index == -1) return;
            item.Handler = null;
            item.Owner.RecordSubscription(Name, false);
            var next = new Listener[listeners.Length - 1];
            Array.Copy(listeners, next, index);
            Array.Copy(listeners, index + 1, next, index, next.Length - index);
            listeners = next;
        }

        // Authority decisions must fail closed if a listener cannot decide.
        internal bool RaiseGuarded(T value)
        {
            bool ok = true;
            foreach (var item in listeners)
                if (item.Handler != null && !item.Owner.IsDisposed)
                    ok &= item.Owner.Invoke(Name, item.Handler, value);
            return ok;
        }

        // Copy on subscription, never on dispatch. Disposals during delivery take effect immediately.
        internal void Raise(T value)
        {
            foreach (var item in listeners)
                if (item.Handler != null && !item.Owner.IsDisposed)
                    item.Owner.Invoke(Name, item.Handler, value);
        }
    }

    public sealed class Change<T>
    {
        public T Before { get; }
        public T After { get; }

        internal Change(T before, T after)
        {
            Before = before;
            After = after;
        }
    }
}
