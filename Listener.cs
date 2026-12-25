// Copyright (C) 2026 Ethan
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Threading;

namespace HoldToRemind
{
    // One recording, from pressing the key to the recognized text. Runs beside the window,
    // because opening a microphone or the model can take a moment.
    class Listener
    {
        const int TailMs = 200;          // people let go of the key a little early
        const float Silence = 0.01f;

        volatile bool stop, cancel, recording;
        volatile float level;
        volatile string text, error;

        public bool Recording { get { return recording; } }
        public bool Stopped { get { return stop; } }
        public float Level { get { return level; } }
        public string Text { get { return text; } }     // null until finished
        public string Error { get { return error; } }

        public Listener()
        {
            Thread t = new Thread(Run);
            t.IsBackground = true;
            t.Start();
        }

        public void Stop() { stop = true; }
        public void Cancel() { cancel = true; }

        void Run()
        {
            try
            {
                float[] samples;
                using (Recorder recorder = new Recorder())
                {
                    recorder.Start();
                    recording = true;
                    Thread load = new Thread(delegate() { try { Speech.Load(); } catch (Exception) { } });   // reported by Recognize
                    load.IsBackground = true;
                    load.Start();
                    while (!stop && !cancel)
                    {
                        Thread.Sleep(30);
                        level = recorder.Level();
                    }
                    if (cancel) return;
                    Thread.Sleep(TailMs);
                    samples = recorder.Stop();
                }
                recording = false;
                if (Recorder.Peak(samples) < Silence) throw new InvalidOperationException("没有听到声音，请检查麦克风");
                string result = Speech.Recognize(samples);
                if (Nothing(result)) throw new InvalidOperationException("没有听清，请再说一遍");
                text = result;
            }
            catch (InvalidOperationException e) { error = e.Message; }
            catch (Exception e)
            {
                Program.Log(e);
                error = e is System.IO.FileNotFoundException ? e.Message : "语音识别不能用，请重新安装松手记";
            }
            finally { recording = false; }
        }

        // The microphone may hear the starting sound of the program. With no voice after it, the model answers with a word like "The." or "我。"
        static bool Nothing(string text)
        {
            string s = text.Trim(" ,.?!，。？！".ToCharArray());
            bool chinese = false;
            foreach (char c in s) if (c >= '\u4e00' && c <= '\u9fff' || c >= '0' && c <= '9') chinese = true;
            return s == "" || (!chinese || s.Length <= 2) && Parser.Parse(s, DateTime.Now).Error != null;
        }
    }
}
