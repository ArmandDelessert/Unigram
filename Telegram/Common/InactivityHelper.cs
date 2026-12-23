//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System;
using System.Threading;
using Telegram.Native;

namespace Telegram.Common
{
    public static class InactivityHelper
    {
        private static Timer _timer;
        private static int _timeout = 60 * 1000;

        private static uint _lastTime = uint.MinValue;

        public static void Initialize(int timeout)
        {
            if (ApiInfo.IsDesktop)
            {
                if (timeout > 0)
                {
                    _timeout = timeout * 1000;

                    if (_timer != null)
                    {
                        _timer.Change(0, 1000);
                    }
                    else
                    {
                        _timer = new Timer(OnTick, null, 0, 1000);
                    }
                }
                else
                {
                    _timer?.Dispose();
                    _timer = null;
                }
            }
        }

        private static void OnTick(object state)
        {
            var lastInput = NativeUtils.GetLastInputTime();

            // Zero means that the time of the last input couldn't be read.
            if (lastInput != 0 && lastInput != _lastTime && GetIdleTime(lastInput) >= _timeout)
            {
                _lastTime = lastInput;
                Detected?.Invoke(null, EventArgs.Empty);
            }
        }

        // Both times are 32-bit and wrap every 49.7 days, so only their 32-bit difference is right.
        // It's signed because injected input can be stamped ahead of the clock.
        private static int GetIdleTime(uint lastInput)
        {
            return unchecked(Environment.TickCount - (int)lastInput);
        }

        public static event EventHandler Detected;

        public static bool IsActive
        {
            get
            {
                var lastInput = NativeUtils.GetLastInputTime();

                if (GetIdleTime(lastInput) >= 60 * 1000)
                {
                    return false;
                }

                return true;
            }
        }
    }
}
