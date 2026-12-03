#pragma once

#include "Controls/RenderCallback.g.h"

namespace winrt::Telegram::Native::Controls::implementation
{
    struct RenderCallback : RenderCallbackT<RenderCallback>
    {
        static bool SetHandler(UIXaml::UIElement const& element, UIDispatching::DispatcherQueueHandler const& handler);
        static bool Invalidate(UIXaml::UIElement const& element);
    };
}

namespace winrt::Telegram::Native::Controls::factory_implementation
{
    struct RenderCallback : RenderCallbackT<RenderCallback, implementation::RenderCallback>
    {
    };
}
