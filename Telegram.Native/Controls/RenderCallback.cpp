#include "pch.h"
#include "RenderCallback.h"
#if __has_include("Controls/RenderCallback.g.cpp")
#include "Controls/RenderCallback.g.cpp"
#endif

#ifdef WINUI3
// Implemented on every UIElement by Unigram's Microsoft.ui.xaml.dll; a stock one has no such interface.
// The handler is an IDispatcherQueueHandler, taken as IUnknown to keep the ABI headers out.
struct __declspec(uuid("46cc9b90-5222-4d98-87c1-ea6f6b179fed"))
    IUIElementRenderCallback : ::IUnknown
{
    virtual HRESULT __stdcall SetRenderHandler(::IUnknown* handler) = 0;
    virtual HRESULT __stdcall InvalidateRender() = 0;
};
#endif

namespace winrt::Telegram::Native::Controls::implementation
{
    bool RenderCallback::SetHandler(UIXaml::UIElement const& element, UIDispatching::DispatcherQueueHandler const& handler)
    {
#ifdef WINUI3
        auto callback = element.try_as<IUIElementRenderCallback>();
        if (callback == nullptr)
        {
            return false;
        }

        // XAML keeps the delegate where the GC can see it, as it does an event handler.
        winrt::check_hresult(callback->SetRenderHandler(static_cast<::IUnknown*>(winrt::get_abi(handler))));
        return true;
#else
        return false;
#endif
    }

    bool RenderCallback::Invalidate(UIXaml::UIElement const& element)
    {
#ifdef WINUI3
        auto callback = element.try_as<IUIElementRenderCallback>();
        if (callback == nullptr)
        {
            return false;
        }

        winrt::check_hresult(callback->InvalidateRender());
        return true;
#else
        return false;
#endif
    }
}
