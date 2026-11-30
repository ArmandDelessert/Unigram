#pragma once

#include "StartupSplash.g.h"

namespace winrt::Telegram::Native::implementation
{
    struct StartupSplash : StartupSplashT<StartupSplash>
    {
        StartupSplash() = default;

        static void Show(int64_t window, winrt::Windows::UI::Color background);
        static void WaitUntilShown();
        static void Hide();
    };
}

namespace winrt::Telegram::Native::factory_implementation
{
    struct StartupSplash : StartupSplashT<StartupSplash, implementation::StartupSplash>
    {
    };
}
