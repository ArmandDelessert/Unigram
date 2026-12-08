//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace Telegram.Controls.Primitives
{
    // ScrollViewer hides its indicators only when the MouseIndicator storyboard completes with the
    // pointer off both bars, and never retries when the pointer leaves one, so they stay up.
    public partial class ScrollBarManager : VisualStateManager
    {
        protected override bool GoToStateCore(Control control, FrameworkElement templateRoot, string stateName, VisualStateGroup group, VisualState state, bool useTransitions)
        {
            // Every state change of every ScrollBar comes through here: stateName is the one test
            // that needs no call into XAML, so it goes first.
            if (stateName == "Collapsed" && group?.Name == "ConsciousStates" && group.CurrentState?.Name == "Expanded")
            {
                var parent1 = control.Parent as Grid;
                var parent2 = parent1?.Parent as Grid;
                var parent3 = parent2?.Parent as Border;

                if (parent3 != null)
                {
                    var scrollViewer = VisualTreeHelper.GetParent(parent3) as ScrollViewer;
                    if (scrollViewer != null)
                    {
                        GoToState(scrollViewer, "NoIndicator", true);
                    }
                }
            }

            return base.GoToStateCore(control, templateRoot, stateName, group, state, useTransitions);
        }
    }
}
