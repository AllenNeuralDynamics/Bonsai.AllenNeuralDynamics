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
            using (Picker(ticks, new CameraVisualizer { ShowSaturation = true, ShowHistogram = true, ExpandSettings = true }))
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
            using (Picker(ticks, new CameraVisualizer { ShowSaturation = true, ShowHistogram = true, ExpandSettings = true }))
            {
                Assert.Empty(gui.FindIdConflicts(() => ticks.OnNext(0)));
            }
        }

        [Fact]
        public void CameraViewsInImGuiTableColumnsHaveNoIdConflicts()
        {
            // As Bonsai.ImGui TableBuilder + TableNextColumnBuilder lay them out: one view per column.
            var columns = new[] { new Subject<int>(), new Subject<int>(), new Subject<int>() };
            using (var gui = new HeadlessImGui())
            using (Picker(columns[0], new CameraVisualizer { ShowSaturation = true, ExpandSettings = true }))
            using (Picker(columns[1], new CameraVisualizer { ShowSaturation = true, ShowHistogram = true, ExpandSettings = true }))
            using (Picker(columns[2], new CameraVisualizer()))
            {
                Assert.Empty(gui.FindIdConflicts(() =>
                {
                    if (Hexa.NET.ImGui.ImGui.BeginTable("##Cameras", 3, Hexa.NET.ImGui.ImGuiTableFlags.Resizable))
                    {
                        foreach (var column in columns)
                            if (Hexa.NET.ImGui.ImGui.TableNextColumn()) column.OnNext(0);
                        Hexa.NET.ImGui.ImGui.EndTable();
                    }
                }));
            }
        }

        [Fact]
        public void CollapsedCameraViewsHaveNoIdConflicts()
        {
            var ticks = new Subject<int>();
            using (var gui = new HeadlessImGui())
            using (Picker(ticks, new CameraVisualizer()))
            using (Picker(ticks, new CameraVisualizer { ShowHistogram = true }))
            {
                Assert.Empty(gui.FindIdConflicts(() => ticks.OnNext(0)));
            }
        }
    }
}
