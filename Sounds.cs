// Copyright (C) 2026 Ethan
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace HoldToRemind
{
    // The program's own sounds, in sets to choose from. Several can play at once: a new one does not cut off the one before.
    static class Sounds
    {
        public const string Start = "start", Stop = "stop", Saved = "saved", Remind = "remind", Check = "check", Undo = "undo", Ok = "ok";
        public static readonly string[] Sets = { "harp", "marimba", "tap", "ripple" };
        public static readonly string[] Names = { "竖琴", "木琴", "轻点", "涟漪" };
        const uint Mapper = 0xFFFFFFFF, Done = 1;
        const string Trial = "trial";
        public const int FileHeader = 44;

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct Format { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort BlockAlign, Bits, Extra; }
        [StructLayout(LayoutKind.Sequential)]
        struct Header { public IntPtr Data; public uint Length, Recorded; public IntPtr User; public uint Flags, Loops; public IntPtr Next, Reserved; }
        [DllImport("winmm.dll")]
        static extern int waveOutOpen(out IntPtr device, uint id, ref Format format, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")]
        static extern int waveOutPrepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")]
        static extern int waveOutUnprepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")]
        static extern int waveOutWrite(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")]
        static extern int waveOutReset(IntPtr device);
        [DllImport("winmm.dll")]
        static extern int waveOutClose(IntPtr device);

        static readonly string file = Path.Combine(Program.Folder, "sounds.txt");
        static readonly object gate = new object();
        static readonly Dictionary<string, int> stops = new Dictionary<string, int>();
        static string chosen = Sets[0];
        static bool on = true;

        // The file holds the name of the set, and "off" after it for silence
        static Sounds()
        {
            try
            {
                string[] s = System.IO.File.ReadAllText(file).Trim().Split(' ');
                if (Array.IndexOf(Sets, s[0]) >= 0) chosen = s[0];
                on = s.Length < 2 || s[1] != "off";
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static string Chosen { get { return chosen; } set { chosen = value; Save(); } }
        public static bool On { get { return on; } set { on = value; Save(); } }
        static void Save() { Program.Keep(file, on ? chosen : chosen + " off"); }

        public static byte[] File(string set, string name) { return Fonts.Resource(set + "-" + name + ".wav"); }

        public static void Play(string name) { if (on) Begin(chosen, name, name); }

        // In the settings, only one at a time
        public static void Try(string set) { Begin(set, Start, Trial); }
        public static void EndTrial() { End(Trial); }

        static void Begin(string set, string name, string kind)
        {
            int turn = Turn(kind, 0);
            Thread t = new Thread(delegate() { Run(set, name, kind, turn); });
            t.IsBackground = true;
            t.Start();
        }

        // Ends this sound, if it is playing
        public static void End(string name) { Turn(name, 1); }

        static int Turn(string name, int more)
        {
            lock (gate)
            {
                int n;
                stops.TryGetValue(name, out n);
                return stops[name] = n + more;
            }
        }

        // Bytes of sound. Something else can follow them in the file.
        public static int Length(byte[] wav) { return Math.Min(BitConverter.ToInt32(wav, 40), wav.Length - FileHeader); }

        // The files are plain 16-bit WAV with the shortest header. Without a loudspeaker it is simply silent.
        static void Run(string set, string name, string kind, int turn)
        {
            IntPtr device = IntPtr.Zero, data = IntPtr.Zero, header = IntPtr.Zero;
            int size = Marshal.SizeOf(typeof(Header));
            try
            {
                byte[] wav = File(set, name);
                Format f = new Format();
                f.Tag = 1;
                f.Channels = BitConverter.ToUInt16(wav, 22);
                f.Rate = BitConverter.ToUInt32(wav, 24);
                f.Bits = 16;
                f.BlockAlign = (ushort)(2 * f.Channels);
                f.BytesPerSecond = f.Rate * f.BlockAlign;
                if (waveOutOpen(out device, Mapper, ref f, IntPtr.Zero, IntPtr.Zero, 0) != 0) { device = IntPtr.Zero; return; }
                Header h = new Header();
                h.Length = (uint)Length(wav);
                h.Data = data = Marshal.AllocHGlobal(Length(wav));
                Marshal.Copy(wav, FileHeader, data, Length(wav));
                header = Marshal.AllocHGlobal(size);
                Marshal.StructureToPtr(h, header, false);
                if (waveOutPrepareHeader(device, header, size) != 0 || waveOutWrite(device, header, size) != 0) return;
                // A little longer than the sound, for a device that never says that it is done
                System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
                double length = 1000.0 * h.Length / f.BytesPerSecond + 1500;
                while ((((Header)Marshal.PtrToStructure(header, typeof(Header))).Flags & Done) == 0 && clock.ElapsedMilliseconds < length && Turn(kind, 0) == turn) Thread.Sleep(20);
            }
            catch (Exception e) { Program.Log(e); }
            finally
            {
                if (device != IntPtr.Zero)
                {
                    waveOutReset(device);
                    if (header != IntPtr.Zero) waveOutUnprepareHeader(device, header, size);
                    waveOutClose(device);
                }
                Marshal.FreeHGlobal(header);
                Marshal.FreeHGlobal(data);
            }
        }
    }
}
