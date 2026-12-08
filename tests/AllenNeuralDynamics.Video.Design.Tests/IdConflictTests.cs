using System;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using AllenNeuralDynamics.Core.Design.Tests;
using OpenCV.Net;
using Xunit;

namespace AllenNeuralDynamics.Video.Design.Tests
{
    public class IdConflictTests
    {
        sealed class Grouped : IGroupedObservable<string, IplImage>
        {
            public Grouped(string key) { Key = key; }
            public string Key { get; }
            public IDisposable Subscribe(IObserver<IplImage> observer) => Observable.Never<IplImage>().Subscribe(observer);
        }

        static IDisposable Picker(Subject<int> ticks, CameraVisualizer settings)
        {
            var cameras = new ReplaySubject<IGroupedObservable<string, IplImage>>();
            cameras.OnNext(new Grouped("Left"));
            cameras.OnNext(new Grouped("Right"));
            return settings.Process(ticks, cameras).Subscribe(_ => { });
        }

        [Fact]
        public void CameraPickerHasNoIdConflicts()
        {
            var ticks = new Subject<int>();
            using (var gui = new HeadlessImGui())
            using (Picker(ticks, new CameraVisualizer { ShowSaturation = true, ShowHistogram = true }))
            {
                Assert.Empty(gui.FindIdConflicts(() => ticks.OnNext(0)));
            }
        }

        [Fact]
        public void TwoCameraViewsInOnePanelHaveNoIdConflicts()
        {
            var ticks = new Subject<int>();
            using (var gui = new HeadlessImGui())
            using (Picker(ticks, new CameraVisualizer()))
            using (Picker(ticks, new CameraVisualizer { ShowSaturation = true, ShowHistogram = true }))
            {
                Assert.Empty(gui.FindIdConflicts(() => ticks.OnNext(0)));
            }
        }
    }
}
