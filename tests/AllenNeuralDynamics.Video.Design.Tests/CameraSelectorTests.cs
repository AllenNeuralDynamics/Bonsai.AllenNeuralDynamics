using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using AllenNeuralDynamics.Core.Design.Tests;
using Bonsai.Expressions;
using Bonsai.Harp;
using Bonsai.Spinnaker;
using OpenCV.Net;
using Xunit;

namespace AllenNeuralDynamics.Video.Design.Tests
{
    public class CameraSelectorTests
    {
        // A camera stream that counts its subscribers.
        sealed class Camera
        {
            public readonly Subject<int> Frames = new Subject<int>();
            public int Subscribers;
            public IObservable<int> Stream => Observable.Create<int>(observer =>
            {
                Subscribers++;
                var subscription = Frames.Subscribe(observer);
                return () => { Subscribers--; subscription.Dispose(); };
            });
        }

        [Fact]
        public void SubscribesOnlyToTheSelectedCamera()
        {
            var received = new List<int>();
            var left = new Camera();
            var right = new Camera();
            using (var selector = new CameraSelector<int>(null, received.Add, null, null))
            {
                selector.Add("Left", left.Stream);
                selector.Add("Right", right.Stream);
                Assert.Equal(new[] { "Left", "Right" }, selector.Names);
                Assert.Equal("Left", selector.Selected);   // the first camera, when none is saved
                Assert.Equal(1, left.Subscribers);
                Assert.Equal(0, right.Subscribers);         // never observed while not selected

                right.Frames.OnNext(99);
                left.Frames.OnNext(1);
                Assert.True(selector.Select("Right"));
                Assert.Equal(0, left.Subscribers);
                Assert.Equal(1, right.Subscribers);
                left.Frames.OnNext(2);
                right.Frames.OnNext(3);
                Assert.Equal(new[] { 1, 3 }, received);
            }
            Assert.Equal(0, right.Subscribers);            // disposing unsubscribes
        }

        [Fact]
        public void TheSavedCameraWinsWhenItArrives()
        {
            var left = new Camera();
            var right = new Camera();
            using (var selector = new CameraSelector<int>("Right", _ => { }, null, null))
            {
                selector.Add("Left", left.Stream);
                Assert.Equal("Left", selector.Selected);   // shown until the saved camera shows up
                selector.Add("Right", right.Stream);
                Assert.Equal("Right", selector.Selected);
                Assert.Equal(0, left.Subscribers);
            }
        }

        [Fact]
        public void SwitchingClearsAndARestartResubscribes()
        {
            var cleared = 0;
            var first = new Camera();
            var restarted = new Camera();
            using (var selector = new CameraSelector<int>(null, _ => { }, null, () => cleared++))
            {
                selector.Add("Left", first.Stream);
                Assert.True(selector.Select("Left"));      // already selected: no resubscribe
                Assert.Equal(1, cleared);
                selector.Add("Left", restarted.Stream);    // same camera, new stream
                Assert.Equal(0, first.Subscribers);
                Assert.Equal(1, restarted.Subscribers);
                Assert.Equal(new[] { "Left" }, selector.Names);
                Assert.False(selector.Select("Unknown"));
            }
        }

        [Fact]
        public void GroupedOverloadShowsThePickedCameraAndSavesIt()
        {
            var settings = new CameraVisualizer();
            var ticks = new Subject<int>();
            var cameras = new ReplaySubject<IGroupedObservable<string, IplImage>>();
            var left = new Subject<IplImage>();
            var right = new Subject<IplImage>();
            var output = new List<IplImage>();
            using (var gui = new HeadlessImGui())
            using (settings.Process(ticks, cameras).Subscribe(output.Add))
            {
                cameras.OnNext(new Grouped<IplImage>("Left", left));
                cameras.OnNext(new Grouped<IplImage>("Right", right));
                var image = new IplImage(new Size(8, 8), IplDepth.U8, 1);
                right.OnNext(image);                        // not selected: ignored
                Assert.Empty(output);
                left.OnNext(image);
                Assert.Single(output);
                gui.Frames(2, () => ticks.OnNext(0));
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void CameraChangedWhileRunningSwitchesWhenPresent()
        {
            // As a PropertyMapping from a schema that arrives after the visualizer started.
            var settings = new CameraVisualizer();
            var ticks = new Subject<int>();
            var cameras = new ReplaySubject<IGroupedObservable<string, IplImage>>();
            var left = new Subject<IplImage>();
            var right = new Subject<IplImage>();
            var output = new List<IplImage>();
            var image = new IplImage(new Size(8, 8), IplDepth.U8, 1);
            using (var gui = new HeadlessImGui())
            using (settings.Process(ticks, cameras).Subscribe(output.Add))
            {
                cameras.OnNext(new Grouped<IplImage>("Left", left));
                settings.Camera = "Right";                  // not there yet: Left stays
                gui.Frames(1, () => ticks.OnNext(0));
                left.OnNext(image);
                Assert.Single(output);

                cameras.OnNext(new Grouped<IplImage>("Right", right));  // shows up: switch to it
                left.OnNext(image);
                Assert.Single(output);
                right.OnNext(image);
                Assert.Equal(2, output.Count);
                Assert.Empty(gui.Errors);
            }
        }

        [Fact]
        public void BonsaiPicksTheOverloadForEachInput()
        {
            // The workflow editor resolves the overload from the input types, as here.
            var ticks = Expression.Constant(Observable.Never<Unit>());
            Build(ticks, Expression.Constant(Observable.Never<IplImage>()));
            Build(ticks, Expression.Constant(Observable.Never<IGroupedObservable<string, IplImage>>()));
            Build(ticks, Expression.Constant(Observable.Never<IGroupedObservable<string, Bonsai.Harp.Timestamped<SpinnakerDataFrame>>>()));
            Build(ticks, Expression.Constant(Observable.Never<IGroupedObservable<string, Bonsai.Harp.Timestamped<IplImage>>>()));
        }

        static void Build(params Expression[] arguments)
        {
            var builder = new CombinatorBuilder { Combinator = new CameraVisualizer() };
            var expression = builder.Build(arguments);
            Assert.Equal(typeof(IObservable<IplImage>), expression.Type);
        }

        sealed class Grouped<T> : IGroupedObservable<string, T>
        {
            readonly IObservable<T> source;
            public Grouped(string key, IObservable<T> source) { Key = key; this.source = source; }
            public string Key { get; }
            public IDisposable Subscribe(IObserver<T> observer) => source.Subscribe(observer);
        }
    }
}
