using System;

namespace AllenNeuralDynamics.Core.Design
{
    /// <summary>
    /// Keeps the latest value of a stream so a visualizer can read it on the UI thread
    /// while values arrive on another thread.
    /// </summary>
    /// <remarks>
    /// Writers replace the whole reference, so readers always see a complete value. Values
    /// must not be mutated after they are set. <see cref="Version"/> increases on each set,
    /// so a reader can tell whether anything changed since the last frame.
    /// </remarks>
    /// <typeparam name="T">The type of the values.</typeparam>
    public sealed class Latest<T> where T : class
    {
        volatile T value;
        long version;

        /// <summary>Gets the latest value, or null if none was set.</summary>
        public T Value => value;

        /// <summary>Gets the number of values set so far.</summary>
        public long Version => System.Threading.Interlocked.Read(ref version);

        /// <summary>Gets whether a value was set.</summary>
        public bool HasValue => value != null;

        /// <summary>Replaces the latest value.</summary>
        public void Set(T newValue)
        {
            value = newValue;
            System.Threading.Interlocked.Increment(ref version);
        }

        /// <summary>Subscribes to <paramref name="source"/> and keeps its latest value.</summary>
        /// <returns>The subscription.</returns>
        public IDisposable Track(IObservable<T> source, Action<Exception> onError)
        {
            return source.Subscribe(new Observer(this, onError));
        }

        sealed class Observer : IObserver<T>
        {
            readonly Latest<T> owner;
            readonly Action<Exception> onError;

            public Observer(Latest<T> owner, Action<Exception> onError)
            {
                this.owner = owner;
                this.onError = onError;
            }

            public void OnNext(T value) => owner.Set(value);

            public void OnError(Exception error) => onError(error);

            public void OnCompleted()
            {
            }
        }
    }
}
