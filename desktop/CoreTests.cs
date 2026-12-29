using System;
using System.Collections.Generic;
using System.IO;

namespace Car401
{
    // Offline protocol tests: no window, serial library, or hardware needed.
    internal static class CoreTests
    {
        private static int assertions;

        private static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException(what);
            assertions++;
        }

        private static void Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { assertions++; return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }

        // Polynomial division, independent of the production CRC shift loop.
        private static byte Remainder(byte seq, char command, int duty)
        {
            long value = (0xA5L << 32) | ((long)seq << 24) |
                         ((long)command << 16) | ((long)duty << 8);
            for (int bit = 39; bit >= 8; --bit)
                if ((value & (1L << bit)) != 0) value ^= 0x107L << (bit - 8);
            return (byte)value;
        }

        private static void Vectors()
        {
            int count = 0;
            const string commands = "WSADQEXMN";
            int[] masks = { 0x55, 0xAA, 0x66, 0x99, 0x96, 0x69, 0, 0, 0 };
            for (int c = 0; c < commands.Length; c++)
            {
                char cmd = commands[c];
                Check(DriveCore.Mask(cmd) == masks[c], "P1 requests");
                int min = c < 6 ? 10 : 0, max = c < 6 ? 70 : 0;
                for (int duty = min; duty <= max; duty += 5)
                    for (int i = 0; i < 256; i++)
                    {
                        byte[] f = DriveCore.Frame((byte)i, cmd, duty);
                        Check(f.Length == 5 && f[0] == 0xA5 && f[1] == i &&
                              f[2] == cmd && f[3] == duty &&
                              f[4] == Remainder((byte)i, cmd, duty), "frame mismatch");
                        count++;
                    }
            }
            Check(BitConverter.ToString(DriveCore.Frame(13, 'W', 30)) ==
                  "A5-0D-57-1E-1D", "recorded frame");
            Throws<ArgumentException>(() => DriveCore.Frame(0, 'T', 35));
            Throws<ArgumentOutOfRangeException>(() => DriveCore.Frame(0, 'X', 5));
            Throws<ArgumentOutOfRangeException>(() => DriveCore.Frame(0, 'W', 0));
            Throws<ArgumentOutOfRangeException>(() => DriveCore.Frame(0, 'W', 71));
            Console.WriteLine("PASS: {0} independent CRC/frame vectors and P1 masks", count);
        }

        private static void Commands()
        {
            var log = new List<byte[]>();
            var c = new DriveCore(log.Add);
            Check(!c.Armed && c.Command == 'X' && c.Duty == 35, "startup");
            c.Press('W', 0); c.Tick(60); c.Release(61);
            Check(log.Count == 0, "locked sends no motion or keepalive");
            c.Arm(100);
            Check(c.Armed && c.Command == 'N' && log.Count == 2 &&
                  log[0][2] == 'X' && log[1][2] == 'M', "explicit arm");
            c.Press('T', 101); c.Arm(102); c.Tick(149);
            Check(log.Count == 2, "invalid press, duplicate arm and early tick ignored");
            c.Tick(150);
            Check(log.Count == 3 && log[2][2] == 'N', "neutral heartbeat");
            long now = 151;
            foreach (char cmd in "WSADQE")
            {
                c.SetDuty(10);
                int index = log.Count;
                c.Press(cmd, now); c.Press(cmd == 'W' ? 'S' : 'W', now+1);
                c.SetDuty(70); c.Tick(now + 49);
                Check(log.Count == index + 1 && c.Command == cmd && log[index][3] == 10,
                      "single direction owner");
                c.Tick(now + 50);
                Check(log.Count == index + 2 && log[index+1][2] == cmd &&
                      log[index+1][3] == 70, "direction heartbeat");
                c.Release(now + 51);
                Check(c.Armed && c.Command == 'N' && log[index+2][2] == 'N' &&
                      log[index+2][3] == 0, "immediate neutral");
                now += 52;
            }
            for (int i = 0; i < 300; i++) { now += 50; c.Tick(now); }
            for (int i = 0; i < log.Count; i++)
                Check(log[i][1] == (i & 255), "sequence wrap");
            c.Lock(); c.Lock();
            Check(!c.Armed && log[log.Count-1][2] == 'X' &&
                  log[log.Count-2][2] == 'X', "repeated explicit stop sent");
            foreach (int bad in new[] { -1, 0, 9, 11, 71, 255 })
                Throws<ArgumentOutOfRangeException>(() => c.SetDuty(bad));
            Check(c.Duty == 70, "invalid input has no effect");
            Console.WriteLine("PASS: arm/press/release, six directions, PWM, 50 ms heartbeat, wrap");
        }

        private static void Protections()
        {
            foreach (Action<DriveCore> stale in new Action<DriveCore>[] {
                c => c.Tick(280), c => c.Press('W', 280), c => c.Release(280),
                c => c.Tick(99), c => c.Arm(280)
            })
            {
                var log = new List<byte[]>();
                var core = new DriveCore(log.Add);
                core.Arm(100);
                stale(core);
                core.Press('W', 290); core.Tick(350); core.Release(351);
                Check(!core.Armed && core.Command == 'X' && log.Count == 3 &&
                      log[2][2] == 'X', "expired action must lock without auto-resume");
            }
            var held = new List<byte[]>();
            var run = new DriveCore(held.Add);
            run.Arm(0); run.Press('W', 3); run.Tick(182);
            Check(run.Armed && held.Count == 4, "179 ms emits only one fresh command");
            run.Tick(362);
            Check(!run.Armed && held.Count == 5 && held[4][2] == 'X', "180 ms stop");
            for (int failOn = 1; failOn <= 6; failOn++)
            {
                int calls = 0;
                DriveCore core = null;
                core = new DriveCore(frame => {
                    if (frame[2] == 'X') Check(!core.Armed && core.Command == 'X', "local lock first");
                    if (++calls == failOn) throw new IOException("simulated I/O failure");
                });
                Throws<IOException>(() => {
                    core.Arm(0); core.Press('Q', 1); core.Tick(51);
                    core.Release(55); core.Lock();
                });
                core.Tick(100); core.Press('W', 110);
                Check(!core.Armed && core.Command == 'X' && calls == failOn,
                      "I/O failure locks locally and propagates");
            }
            Console.WriteLine("PASS: delay, clock rollback, no motion backlog or auto-resume, six write failures");
        }

        public static void Main()
        {
            Vectors();
            Commands();
            Protections();
            Console.WriteLine("PASS: {0} assertions, mock transport only", assertions);
        }
    }
}
