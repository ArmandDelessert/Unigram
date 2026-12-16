//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System;
using System.Runtime.InteropServices;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;

namespace Telegram.Common
{
    /// <summary>
    /// Writes <see cref="ToggleButton.IsChecked"/> on behalf of an x:Bind, so a failure there
    /// cannot take the rest of the page's bindings with it.
    /// </summary>
    /// <remarks>
    /// Checking a RadioButton makes XAML look up the root of every other checked button in its
    /// group, in any page this view ever built. For a page that is gone that root may be collected
    /// but not released yet, and then put_IsChecked returns a bare E_FAIL after the value was
    /// applied. A GroupName that no two instances of a page share avoids it; here it is contained:
    /// a throw would escape the generated Bindings.Loading and abandon every remaining binding on
    /// the page. The same E_FAIL has been reported from CheckBox, which has no group, and that one
    /// is not explained.
    /// </remarks>
    public static class ToggleHelper
    {
        public static bool GetIsChecked(DependencyObject obj)
        {
            return (bool)obj.GetValue(IsCheckedProperty);
        }

        // Everything happens here rather than in a change callback, because a binding's first write
        // is usually false, which is this property's default, and a change callback does not run
        // for it. Subscribing there left every toggle that starts unchecked with no Checked handler,
        // so the user's click never reached the view model and the setting was silently dropped.
        // The setter is the one door in: the generated x:Bind calls it, and so does XAML markup.
        public static void SetIsChecked(DependencyObject obj, bool value)
        {
            obj.SetValue(IsCheckedProperty, value);

            if (obj is ToggleButton toggle)
            {
                Attach(toggle);

                Write(toggle, value, true);
            }
        }

        // bool and not bool?: every binding this stands in for carries a bool, and a nullable value
        // crosses the ABI boxed - one more moving part on the exact path that is failing.
        public static readonly DependencyProperty IsCheckedProperty =
            DependencyProperty.RegisterAttached("IsChecked", typeof(bool), typeof(ToggleHelper), new PropertyMetadata(false));

        private static readonly DependencyProperty AttachedProperty =
            DependencyProperty.RegisterAttached("Attached", typeof(bool), typeof(ToggleHelper), new PropertyMetadata(false));

        private static bool _reported;

        private static void Attach(ToggleButton toggle)
        {
            // Both handlers are static methods, so the delegate holds nothing that could keep the
            // element alive: the element owns the subscription and takes it to the grave. There is
            // deliberately no matching -=, because there is nothing to detach it from.
            if ((bool)toggle.GetValue(AttachedProperty) is false)
            {
                toggle.SetValue(AttachedProperty, true);

                toggle.Checked += OnToggled;
                toggle.Unchecked += OnToggled;
            }
        }

        // The other half of Mode=TwoWay: the user's click lands on the real property, and pushing it
        // back into this one is what lets the binding carry it to the view model.
        private static void OnToggled(object sender, RoutedEventArgs e)
        {
            if (sender is ToggleButton toggle)
            {
                SetIsChecked(toggle, toggle.IsChecked is true);
            }
        }

        /// <summary>
        /// Checks a radio button the user clicked, as RadioButton.OnToggle does. False when that
        /// failed, and then Checked has not been raised even though the value usually holds.
        /// </summary>
        public static bool Toggle(RadioButton toggle)
        {
            if (Write(toggle, true, true))
            {
                return true;
            }

            // OnToggled was not called either, and a binding gets to the view model from here.
            toggle.SetValue(IsCheckedProperty, true);
            return false;
        }

        private static bool Write(ToggleButton toggle, bool value, bool retry)
        {
            try
            {
                toggle.IsChecked = value;
                return true;
            }
            catch (Exception ex)
            {
                Report(toggle, value, ex, retry);
                return false;
            }
        }

        private static void Report(ToggleButton toggle, bool value, Exception ex, bool retry)
        {
            try
            {
                ReportCore(toggle, value, ex, retry);
            }
            catch
            {
                // Diagnostics do not get to break the thing they are diagnosing. Reading XamlRoot
                // alone can throw E_POINTER once the window is gone.
            }
        }

        private static void ReportCore(ToggleButton toggle, bool value, Exception ex, bool retry)
        {
            // Reading it back is not a probe but the repair condition below: the failing write
            // applies the value before it throws, so most of the time there is nothing to repair.
            var current = toggle.IsChecked;

            Logger.Error(string.Format("IsChecked = {0} failed on {1} '{2}' group '{3}', now {4} -> {5} 0x{6:X8}, loaded {7}, root {8}, parent {9}",
                value,
                toggle.GetType().Name,
                toggle.Name,
                toggle is RadioButton radio ? radio.GroupName : null,
                current?.ToString() ?? "null",
                ex.GetType().Name,
                Marshal.GetHRForException(ex),
                toggle.IsLoaded,
                toggle.XamlRoot != null,
                toggle.Parent != null));

            if (retry && current != value)
            {
                // Only when the value did not stick, and then it is repair rather than diagnosis:
                // the write that failed usually applies before it throws, and re-running one that
                // already took hold would be a no-op anyway.
                toggle.PostOnUIThread(() =>
                {
                    Logger.Error("retrying IsChecked = " + value);
                    Write(toggle, value, false);
                });
            }

            // One report per session: the log tail carries every occurrence, and a page full of
            // toggles would otherwise send a report each.
            if (_reported is false)
            {
                _reported = true;
                Logger.Exception(ex);
            }
        }
    }
}
