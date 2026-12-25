// Copyright (C) 2026 Ethan
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace HoldToRemind
{
    // Offline speech recognition: the SenseVoice model, run by sherpa-onnx.
    // The offsets below belong to the sherpa-onnx 2.0.4 library (64-bit) in the engine folder.
    static class Speech
    {
        const string Library = "sherpa-onnx-c-api", Model = "model.int8.onnx", Tokens = "tokens.txt";
        const int IdleMinutes = 5;

        [StructLayout(LayoutKind.Explicit, Size = 640)]
        struct Config
        {
            [FieldOffset(0)] public int SampleRate;
            [FieldOffset(4)] public int FeatureDim;
            [FieldOffset(104)] public IntPtr Tokens;
            [FieldOffset(112)] public int Threads;
            [FieldOffset(120)] public IntPtr Provider;
            [FieldOffset(160)] public IntPtr SenseVoiceModel;
            [FieldOffset(168)] public IntPtr SenseVoiceLanguage;
            [FieldOffset(176)] public int SenseVoiceNumbersAsDigits;
            [FieldOffset(544)] public IntPtr DecodingMethod;
        }

        [DllImport(Library)]
        static extern IntPtr SherpaOnnxCreateOfflineRecognizer(ref Config config);
        [DllImport(Library)]
        static extern void SherpaOnnxDestroyOfflineRecognizer(IntPtr recognizer);
        [DllImport(Library)]
        static extern IntPtr SherpaOnnxCreateOfflineStream(IntPtr recognizer);
        [DllImport(Library)]
        static extern void SherpaOnnxDestroyOfflineStream(IntPtr stream);
        [DllImport(Library)]
        static extern void SherpaOnnxAcceptWaveformOffline(IntPtr stream, int sampleRate, float[] samples, int count);
        [DllImport(Library)]
        static extern void SherpaOnnxDecodeOfflineStream(IntPtr recognizer, IntPtr stream);
        [DllImport(Library)]
        static extern IntPtr SherpaOnnxGetOfflineStreamResult(IntPtr stream);
        [DllImport(Library)]
        static extern void SherpaOnnxDestroyOfflineRecognizerResult(IntPtr result);

        static readonly object gate = new object();
        static IntPtr recognizer;
        static DateTime used;

        // Takes about a second, so it starts while the user is still speaking
        public static void Load()
        {
            lock (gate)
            {
                used = DateTime.Now;
                if (recognizer != IntPtr.Zero) return;
                // Relative names: the library may not open a path with Chinese letters
                Environment.CurrentDirectory = AppDomain.CurrentDomain.BaseDirectory;
                if (!File.Exists(Model) || !File.Exists(Tokens)) throw new FileNotFoundException("缺少语音模型，请重新安装松手记");
                Config c = new Config();
                c.SampleRate = Recorder.SampleRate;
                c.FeatureDim = 80;
                c.Threads = Math.Min(4, Environment.ProcessorCount);
                c.SenseVoiceNumbersAsDigits = 1;
                c.Tokens = Marshal.StringToHGlobalAnsi(Tokens);
                c.Provider = Marshal.StringToHGlobalAnsi("cpu");
                c.SenseVoiceModel = Marshal.StringToHGlobalAnsi(Model);
                c.SenseVoiceLanguage = Marshal.StringToHGlobalAnsi("zh");
                c.DecodingMethod = Marshal.StringToHGlobalAnsi("greedy_search");
                try { recognizer = SherpaOnnxCreateOfflineRecognizer(ref c); }
                finally
                {
                    foreach (IntPtr p in new IntPtr[] { c.Tokens, c.Provider, c.SenseVoiceModel, c.SenseVoiceLanguage, c.DecodingMethod })
                        Marshal.FreeHGlobal(p);
                }
                if (recognizer == IntPtr.Zero) throw new InvalidOperationException("语音模型打不开，请重新安装松手记");
            }
        }

        public static string Recognize(float[] samples)
        {
            // Some silence around the speech: without it the first word is misheard more often
            float[] padded = new float[samples.Length + Recorder.SampleRate];
            samples.CopyTo(padded, Recorder.SampleRate / 2);
            lock (gate)
            {
                Load();
                IntPtr stream = SherpaOnnxCreateOfflineStream(recognizer);
                try
                {
                    SherpaOnnxAcceptWaveformOffline(stream, Recorder.SampleRate, padded, padded.Length);
                    SherpaOnnxDecodeOfflineStream(recognizer, stream);
                    IntPtr result = SherpaOnnxGetOfflineStreamResult(stream);
                    try { return Utf8(Marshal.ReadIntPtr(result)).Trim(); }   // the first field is the text
                    finally { SherpaOnnxDestroyOfflineRecognizerResult(result); }
                }
                finally
                {
                    SherpaOnnxDestroyOfflineStream(stream);
                    used = DateTime.Now;
                }
            }
        }

        // The model takes a few hundred MB of memory: give it back when it is not needed
        public static void UnloadWhenIdle()
        {
            if (!Monitor.TryEnter(gate)) return;
            try
            {
                if (recognizer == IntPtr.Zero || Math.Abs((DateTime.Now - used).TotalMinutes) < IdleMinutes) return;
                SherpaOnnxDestroyOfflineRecognizer(recognizer);
                recognizer = IntPtr.Zero;
            }
            finally { Monitor.Exit(gate); }
        }

        static string Utf8(IntPtr p)
        {
            if (p == IntPtr.Zero) return "";
            int n = 0;
            while (Marshal.ReadByte(p, n) != 0) n++;
            byte[] bytes = new byte[n];
            Marshal.Copy(p, bytes, 0, n);
            return Encoding.UTF8.GetString(bytes);
        }
    }
}
