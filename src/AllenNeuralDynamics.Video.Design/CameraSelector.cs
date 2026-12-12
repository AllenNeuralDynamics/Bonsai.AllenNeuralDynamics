using System;
using System.Collections.Generic;
using System.Reactive.Disposables;
using System.Reactive.Linq;

namespace AllenNeuralDynamics.Video.Design
{
    /// <summary>
    /// Keeps the cameras of a grouped stream and subscribes to the selected one only, like
    /// <c>Switch</c>: frames of the other cameras are never observed by the UI.
    /// </summary>
    /// <remarks>
    /// Cameras can arrive on any thread; selection happens on the UI thread. The camera list is
    /// copied for the UI only when it changes. When the preferred camera (the saved selection)
    /// arrives, it is selected; until then, the first camera is.
    /// </remarks>
    internal sealed class CameraSelector<TFrame> : IDisposable
    {
        readonly object gate = new object();
        // Serializes switches (UI thread and camera threads), so the subscription always matches Selected.
        readonly object switchGate = new object();
        readonly List<string> names = new List<string>();
        readonly Dictionary<string, IObservable<TFrame>> streams = new Dictionary<string, IObservable<TFrame>>();
        readonly SerialDisposable current = new SerialDisposable();
        readonly Action<TFrame> onFrame;
        readonly Action<Exception> onError;
        readonly Action onSwitched;
        string preferred;
        string selected;
        string[] snapshot = new string[0];
        bool disposed;

        /// <param name="preferred">The camera to select when it arrives (the saved selection), or null for the first.</param>
        /// <param name="onFrame">Receives the frames of the selected camera.</param>
        /// <param name="onError">Receives errors of the selected camera's stream.</param>
        /// <param name="onSwitched">Called after the selection changes (for example, to clear the old image).</param>
        public CameraSelector(string preferred, Action<TFrame> onFrame, Action<Exception> onError, Action onSwitched)
        {
            this.preferred = string.IsNullOrEmpty(preferred) ? null : preferred;
            this.onFrame = onFrame ?? throw new ArgumentNullException(nameof(onFrame));
            this.onError = onError ?? (_ => { });
            this.onSwitched = onSwitched ?? (() => { });
        }

        /// <summary>Gets the names of the cameras seen so far, in arrival order.</summary>
        public string[] Names
        {
            get { lock (gate) return snapshot; }
        }

        /// <summary>Gets the selected camera, or null before any camera arrived.</summary>
        public string Selected
        {
            get { lock (gate) return selected; }
        }

        /// <summary>Adds a camera. Called from the cameras stream (any thread).</summary>
        public void Add(string name, IObservable<TFrame> frames)
        {
            if (name == null || frames == null) return;
            bool select, resubscribe;
            lock (gate)
            {
                if (disposed) return;
                if (!streams.ContainsKey(name))
                {
                    names.Add(name);
                    snapshot = names.ToArray();
                }
                streams[name] = frames;
                // A new stream for the selected camera (it restarted) replaces the old one.
                resubscribe = name == selected;
                // The saved camera wins as soon as it shows up; otherwise keep the first one.
                select = selected == null || name == preferred || resubscribe;
            }
            if (select) Switch(name, resubscribe);
        }

        /// <summary>Selects <paramref name="name"/>: unsubscribes from the previous camera and subscribes to it.</summary>
        public bool Select(string name) => Switch(name, force: false);

        bool Switch(string name, bool force)
        {
            lock (switchGate)
            {
                IObservable<TFrame> frames;
                lock (gate)
                {
                    if (disposed || name == null || !streams.TryGetValue(name, out frames)) return false;
                    if (name == selected && !force && subscribed) return true;
                    selected = name;
                }
                // Unsubscribe first, so frames of two cameras never interleave.
                current.Disposable = Disposable.Empty;
                onSwitched();
                current.Disposable = frames.Subscribe(onFrame, onError);
                subscribed = true;
                return true;
            }
        }

        bool subscribed;

        /// <summary>Makes <paramref name="name"/> the camera to select when it arrives, and selects it if present.</summary>
        public void Prefer(string name)
        {
            lock (gate) preferred = string.IsNullOrEmpty(name) ? null : name;
            if (name != null) Select(name);
        }

        public void Dispose()
        {
            lock (gate) disposed = true;
            current.Dispose();
        }
    }
}
