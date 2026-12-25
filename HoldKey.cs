// Copyright (C) 2026 Ethan
// SPDX-License-Identifier: GPL-3.0-only

using System;

namespace HoldToRemind
{
    // One key works as before when tapped, and starts a recording when held.
    // Fed by the keyboard hook. Looks at no other key than to let combinations through.
    class HoldKey
    {
        const int RightAlt = 0xA5, LeftCtrl = 0xA2, FakeCtrlScan = 0x21D;
        const int PrepareMs = 200, HoldMs = 500, MaxMs = 60000;
        enum State { Idle, Pending, Holding, Passing, Drain }

        public int Key;
        public event EventHandler Prepare, Started, Ended, Cancelled;   // Prepare: probably a hold, start recording
        State state;
        int scan;
        bool extended, prepared;
        DateTime since, last;

        public HoldKey(int key) { Key = key; }
        public bool Idle { get { return state == State.Idle; } }

        // true: Windows and other programs do not get this key event
        public bool OnKey(int key, int scanCode, bool isExtended, bool down)
        {
            DateTime now = DateTime.Now;
            // Some keyboard layouts (AltGr) send a made-up left Ctrl along with right Alt
            if (Key == RightAlt && key == LeftCtrl && scanCode == FakeCtrlScan) return state != State.Passing;
            if (key != Key)
            {
                if ((state != State.Pending && state != State.Holding) || !down) return false;
                // A combination such as Alt+Tab, also after a long hold: pass on both, in the right order
                state = State.Passing;
                Cancel();
                Native.Send(Key, scan, extended, true);
                Native.Send(key, scanCode, isExtended, true);
                return true;
            }
            if (down)
            {
                bool repeat = (now - last).TotalMilliseconds < 1500;
                last = now;
                // A key-up can get lost, for example on the lock screen
                if (!repeat && state != State.Holding) state = State.Idle;
                if (state == State.Idle)
                {
                    if (Native.ModifierDown()) { state = State.Passing; return false; }
                    state = State.Pending;
                    prepared = false;
                    since = now;
                    scan = scanCode;
                    extended = isExtended;
                }
                return state != State.Passing;
            }
            State before = state;
            state = State.Idle;
            last = DateTime.MinValue;
            if (before == State.Pending)
            {
                Cancel();
                Native.Send(Key, scan, extended, true);
                Native.Send(Key, scan, extended, false);
            }
            if (before == State.Holding && Ended != null) Ended(this, EventArgs.Empty);
            return before == State.Pending || before == State.Holding || before == State.Drain;
        }

        void Cancel()
        {
            if (prepared && Cancelled != null) Cancelled(this, EventArgs.Empty);
            prepared = false;
        }

        // Called every few milliseconds
        public void Tick()
        {
            double ms = (DateTime.Now - since).TotalMilliseconds;
            if (state == State.Pending && Native.MouseDown())
            {
                // Alt+click or Alt+drag, not speech
                state = State.Passing;
                Cancel();
                Native.Send(Key, scan, extended, true);
            }
            else if (state == State.Pending && !prepared && ms >= PrepareMs)
            {
                prepared = true;
                if (Prepare != null) Prepare(this, EventArgs.Empty);
            }
            else if (state == State.Pending && ms >= HoldMs)
            {
                state = State.Holding;
                if (Started != null) Started(this, EventArgs.Empty);
            }
            else if (state == State.Holding && ms >= MaxMs)
            {
                state = State.Drain;
                if (Ended != null) Ended(this, EventArgs.Empty);
            }
        }
    }
}
