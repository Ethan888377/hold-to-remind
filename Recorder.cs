// Copyright (C) 2026 Ethan
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace HoldToRemind
{
    // Records the default microphone into memory. Nothing is written to disk.
    // All calls must come from one thread.
    class Recorder : IDisposable
    {
        public const int SampleRate = 16000, MaxSeconds = 61;
        const int BlockSamples = SampleRate / 20;
        const uint Mapper = 0xFFFFFFFF, Done = 1;

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct Format { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort BlockAlign, Bits, Extra; }
        [StructLayout(LayoutKind.Sequential)]
        struct Header { public IntPtr Data; public uint Length, Recorded; public IntPtr User; public uint Flags, Loops; public IntPtr Next, Reserved; }

        [DllImport("winmm.dll")]
        static extern int waveInOpen(out IntPtr device, uint id, ref Format format, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")]
        static extern int waveInPrepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")]
        static extern int waveInUnprepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")]
        static extern int waveInAddBuffer(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")]
        static extern int waveInStart(IntPtr device);
        [DllImport("winmm.dll")]
        static extern int waveInReset(IntPtr device);
        [DllImport("winmm.dll")]
        static extern int waveInClose(IntPtr device);

        static readonly int HeaderSize = Marshal.SizeOf(typeof(Header));
        readonly int blocks = MaxSeconds * SampleRate / BlockSamples;
        IntPtr device, data, headers;
        int seen;

        public void Start()
        {
            Format f = new Format();
            f.Tag = 1;
            f.Channels = 1;
            f.Rate = SampleRate;
            f.Bits = 16;
            f.BlockAlign = 2;
            f.BytesPerSecond = SampleRate * 2;
            Check(waveInOpen(out device, Mapper, ref f, IntPtr.Zero, IntPtr.Zero, 0));
            data = Marshal.AllocHGlobal(blocks * BlockSamples * 2);
            headers = Marshal.AllocHGlobal(blocks * HeaderSize);
            for (int i = 0; i < blocks; i++)
            {
                Header h = new Header();
                h.Data = new IntPtr(data.ToInt64() + i * BlockSamples * 2);
                h.Length = BlockSamples * 2;
                Marshal.StructureToPtr(h, At(i), false);
                Check(waveInPrepareHeader(device, At(i), HeaderSize));
                Check(waveInAddBuffer(device, At(i), HeaderSize));
            }
            Check(waveInStart(device));
        }

        // Loudness of the newest finished block, 0 to 1
        public float Level()
        {
            while (seen < blocks && (Read(seen).Flags & Done) != 0) seen++;
            return seen == 0 ? 0 : Peak(Samples(seen - 1));
        }

        public float[] Stop()
        {
            waveInReset(device);   // hands back the block that is not full yet
            List<float> all = new List<float>();
            for (int i = 0; i < blocks; i++) all.AddRange(Samples(i));
            return all.ToArray();
        }

        public static float Peak(float[] samples)
        {
            float peak = 0;
            foreach (float s in samples) peak = Math.Max(peak, Math.Abs(s));
            return peak;
        }

        float[] Samples(int block)
        {
            Header h = Read(block);
            short[] raw = new short[Math.Min(h.Recorded, h.Length) / 2];
            Marshal.Copy(h.Data, raw, 0, raw.Length);
            return Array.ConvertAll(raw, delegate(short s) { return s / 32768f; });
        }

        IntPtr At(int i) { return new IntPtr(headers.ToInt64() + i * HeaderSize); }
        Header Read(int i) { return (Header)Marshal.PtrToStructure(At(i), typeof(Header)); }

        static void Check(int error)
        {
            if (error != 0) throw new InvalidOperationException("打不开麦克风，请检查是否已连接，并在 Windows 隐私设置里允许桌面应用使用麦克风（" + error + "）");
        }

        public void Dispose()
        {
            if (device != IntPtr.Zero)
            {
                waveInReset(device);
                if (headers != IntPtr.Zero)
                    for (int i = 0; i < blocks; i++) waveInUnprepareHeader(device, At(i), HeaderSize);
                waveInClose(device);
                device = IntPtr.Zero;
            }
            if (headers != IntPtr.Zero) Marshal.FreeHGlobal(headers);
            if (data != IntPtr.Zero) Marshal.FreeHGlobal(data);
            headers = data = IntPtr.Zero;
        }
    }
}
