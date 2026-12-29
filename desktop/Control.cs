using System;

namespace Car401
{
    // One UI thread owns this state machine. A write either accepts one complete
    // frame or throws. The owner supplies monotonic Stopwatch milliseconds.
    public sealed class DriveCore
    {
        public const int HeartbeatMs = 50;
        public const int DeadlineMs = 180;
        private readonly Action<byte[]> write;
        private byte sequence;
        private long lastSend;

        public bool Armed { get; private set; }
        public char Command { get; private set; }
        public int Duty { get; private set; }

        public DriveCore(Action<byte[]> write)
        {
            this.write = write ?? throw new ArgumentNullException(nameof(write));
            Duty = 35;
            DisarmLocal();
        }

        public void SetDuty(int percent)
        {
            if (percent < 10 || percent > 70 || percent % 5 != 0)
                throw new ArgumentOutOfRangeException(nameof(percent));
            Duty = percent;
        }

        // Paired P1 bits for FL, FR, RL, RR. This is a commanded direction mask,
        // not actual MCU data and not the instantaneous PWM output.
        public static int Mask(char cmd)
        {
            switch (cmd)
            {
                case 'W': return 0x55;
                case 'S': return 0xAA;
                case 'A': return 0x66;
                case 'D': return 0x99;
                case 'Q': return 0x96;
                case 'E': return 0x69;
                default: return 0;
            }
        }

        public static byte[] Frame(byte seq, char cmd, int duty)
        {
            if (Mask(cmd) == 0)
            {
                if (cmd != 'X' && cmd != 'M' && cmd != 'N')
                    throw new ArgumentException("Unknown command.", nameof(cmd));
                if (duty != 0) throw new ArgumentOutOfRangeException(nameof(duty));
            }
            else if (duty < 1 || duty > 70)
                throw new ArgumentOutOfRangeException(nameof(duty));

            byte[] packet = { 0xA5, seq, (byte)cmd, (byte)duty, 0 };
            int crc = 0;
            for (int i = 0; i < 4; i++)
            {
                crc ^= packet[i];
                for (int bit = 0; bit < 8; bit++)
                    crc = ((crc << 1) ^ ((crc & 0x80) != 0 ? 7 : 0)) & 255;
            }
            packet[4] = (byte)crc;
            return packet;
        }

        private void DisarmLocal()
        {
            Armed = false;
            Command = 'X';
        }

        private void Send(char cmd)
        {
            byte seq = sequence;
            sequence = unchecked((byte)(sequence + 1));
            try
            {
                write(Frame(seq, cmd, Mask(cmd) != 0 ? Duty : 0));
            }
            catch
            {
                DisarmLocal();
                throw;
            }
        }

        public void Lock()
        {
            DisarmLocal();
            Send('X');
        }

        public void Arm(long nowMs)
        {
            if (Armed)
            {
                CheckLease(nowMs);
                return;
            }
            Lock(); // X resets the MCU sequence window, even after host restart.
            if (nowMs < 0) return;
            Send('M');
            lastSend = nowMs;
            Command = 'N';
            Armed = true;
        }

        private bool CheckLease(long nowMs)
        {
            if (!Armed) return false;
            if (nowMs >= lastSend && nowMs - lastSend < DeadlineMs) return true;
            Lock();
            return false;
        }

        private void SetCommand(char cmd, long nowMs)
        {
            Send(cmd);
            Command = cmd;
            lastSend = nowMs;
        }

        public void Press(char cmd, long nowMs)
        {
            if (!CheckLease(nowMs) || Command != 'N' || Mask(cmd) == 0) return;
            SetCommand(cmd, nowMs);
        }

        public void Release(long nowMs)
        {
            if (!CheckLease(nowMs) || Command == 'N') return;
            SetCommand('N', nowMs);
        }

        public void Tick(long nowMs)
        {
            if (!CheckLease(nowMs) || nowMs - lastSend < HeartbeatMs) return;
            // Never catch up with a burst of stale motion commands.
            SetCommand(Command, nowMs);
        }
    }
}
