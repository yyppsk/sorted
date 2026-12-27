using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Sorted {
    public enum Sound { Tap, On, Off, Open, Close }

    /// <summary>
    /// Quiet clicks for things the user presses. They are worked out here instead of coming from sound files, and nothing
    /// ever makes a sound by itself.
    /// </summary>
    public static class Sounds {
        const int Rate = 44100;

        /// <summary>Follows the setting.</summary>
        public static bool On = true;
        /// <summary>Tests listen here instead of using the speakers.</summary>
        public static Action<Sound> Out = Speak;

        static readonly Dictionary<Sound, IntPtr> ready = new Dictionary<Sound, IntPtr>();

        public static void Play(Sound sound) { if (On) Out(sound); }

        /// <summary>Which sound belongs to a button that was just pressed. The window's own buttons stay silent, as Windows' are.</summary>
        public static void Pressed(FrameworkElement button) {
            if (button.Name == "MinimizeWindow" || button.Name == "MaximizeWindow" || button.Name == "CloseWindow") return;
            var toggle = button as ToggleButton;
            if (toggle == null || button is RadioButton) Play(Sound.Tap);
            else if (button is CheckBox) Play(toggle.IsChecked == true ? Sound.On : Sound.Off);
            else Play(toggle.IsChecked == true ? Sound.Open : Sound.Close);
        }

        /// <summary>A click is a short low knock with a brighter edge that is gone almost at once.</summary>
        public static byte[] Wave(Sound sound) {
            double pitch = sound == Sound.On ? 1.2 : sound == Sound.Off ? 0.88 : sound == Sound.Open ? 1.0 : sound == Sound.Close ? 0.8 : 1.08;
            double loud = sound == Sound.Open || sound == Sound.Close ? 0.10 : 0.12;
            int length = Rate * 90 / 1000; // the click itself takes about 30 ms, and the silence after it lets the speakers finish
            var noise = new Random(7); double last = 0;
            var data = new MemoryStream(); var w = new BinaryWriter(data);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + length * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
            w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(length * 2);
            for (int i = 0; i < length; i++) {
                double t = i / (double)Rate, hiss = noise.NextDouble() * 2 - 1, edge = hiss - last; last = hiss;
                double v = 0.75 * Math.Sin(2 * Math.PI * 340 * pitch * t) * Math.Exp(-t / 0.007) + 0.35 * Math.Sin(2 * Math.PI * 1750 * pitch * t) * Math.Exp(-t / 0.0022) + 0.10 * edge * Math.Exp(-t / 0.0008);
                v *= Math.Min(1, t / 0.0006); // starts from nothing, so there is no pop
                w.Write((short)(Math.Max(-1, Math.Min(1, v)) * loud * short.MaxValue));
            }
            return data.ToArray();
        }

        [DllImport("winmm.dll")] static extern bool PlaySoundW(IntPtr sound, IntPtr module, uint flags);

        /// <summary>Off the window's thread, because waking up the speakers can take a moment.</summary>
        static void Speak(Sound sound) {
            ThreadPool.QueueUserWorkItem(x => {
                lock (ready) {
                    IntPtr wave;
                    if (!ready.TryGetValue(sound, out wave)) {
                        // Windows reads it while it plays, so it has to stay in one place
                        var bytes = Wave(sound); wave = Marshal.AllocHGlobal(bytes.Length); Marshal.Copy(bytes, 0, wave, bytes.Length); ready[sound] = wave;
                    }
                    PlaySoundW(wave, IntPtr.Zero, 1 | 2 | 4); // don't wait, no default beep, from memory
                }
            });
        }
    }
}
