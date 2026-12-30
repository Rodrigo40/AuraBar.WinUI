using System.Numerics;
using AuraBar.WinUI.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Animation;

namespace AuraBar.WinUI.Services;

/// <summary>
/// Motor leve de animações gerais do menu da RRZC BAR (WinUI 3 Composition + Storyboard):
/// - Entrada de popups e janelas (Fade, SlideEdge, SpringPop, LiquidExpand)
/// - Efeitos de hover em ícones e botões (SoftScale, NeonPulse, FloatLift, MagneticGlow)
/// - Feedback tátil de clique (Bounce, NeonFlash, MicroPress)
/// - Animação em cascata da gaveta retrátil inline
/// </summary>
public static class MenuAnimationHelper
{
    public static void PlayPopupEntrance(UIElement target, AppSettings cfg)
    {
        if (target == null || !cfg.EnablePopupAnimations || cfg.MenuOpenAnimation == MenuOpenAnimation.None)
            return;

        double speed = Math.Clamp(cfg.MenuAnimationSpeed, 0.4, 2.0);
        var dur = TimeSpan.FromMilliseconds(Math.Clamp(135.0 / speed, 60, 320));

        target.OpacityTransition = new ScalarTransition { Duration = dur };
        target.TranslationTransition = new Vector3Transition { Duration = dur };
        target.ScaleTransition = new Vector3Transition { Duration = dur };

        switch (cfg.MenuOpenAnimation)
        {
            case MenuOpenAnimation.Fade:
                target.Opacity = 0.0;
                target.DispatcherQueue?.TryEnqueue(() => target.Opacity = 1.0);
                break;

            case MenuOpenAnimation.SlideEdge:
                target.Opacity = 0.0;
                target.Translation = cfg.Position == DockEdge.Bottom
                    ? new Vector3(0, 18, 0)
                    : new Vector3(0, -18, 0);
                target.DispatcherQueue?.TryEnqueue(() =>
                {
                    target.Opacity = 1.0;
                    target.Translation = Vector3.Zero;
                });
                break;

            case MenuOpenAnimation.SpringPop:
                target.Opacity = 0.0;
                target.Scale = new Vector3(0.92f, 0.92f, 1f);
                target.Translation = new Vector3(0, -10, 0);
                target.DispatcherQueue?.TryEnqueue(() =>
                {
                    target.Opacity = 1.0;
                    target.Scale = Vector3.One;
                    target.Translation = Vector3.Zero;
                });
                break;

            case MenuOpenAnimation.LiquidExpand:
                target.Opacity = 0.0;
                target.Scale = new Vector3(0.84f, 0.96f, 1f);
                target.DispatcherQueue?.TryEnqueue(() =>
                {
                    target.Opacity = 1.0;
                    target.Scale = Vector3.One;
                });
                break;
        }
    }

    public static void AttachInteractiveEffects(FrameworkElement el, Func<AppSettings> getSettings)
    {
        if (el == null) return;

        el.Loaded += (_, _) =>
        {
            if (el.ActualWidth > 0 && el.ActualHeight > 0)
                el.CenterPoint = new Vector3((float)(el.ActualWidth * 0.5), (float)(el.ActualHeight * 0.5), 0);
        };
        el.SizeChanged += (_, args) =>
        {
            el.CenterPoint = new Vector3((float)(args.NewSize.Width * 0.5), (float)(args.NewSize.Height * 0.5), 0);
        };

        el.PointerEntered += (_, _) =>
        {
            var cfg = getSettings();
            if (cfg.MenuHoverEffect == MenuHoverEffect.None) return;

            double speed = Math.Clamp(cfg.MenuAnimationSpeed, 0.4, 2.0);
            var dur = TimeSpan.FromMilliseconds(Math.Clamp(85.0 / speed, 45, 220));
            el.ScaleTransition ??= new Vector3Transition { Duration = dur };
            el.TranslationTransition ??= new Vector3Transition { Duration = dur };
            el.OpacityTransition ??= new ScalarTransition { Duration = dur };

            float s = (float)Math.Clamp(cfg.MenuHoverScale, 1.0, 1.35);
            switch (cfg.MenuHoverEffect)
            {
                case MenuHoverEffect.SoftScale:
                    el.Scale = new Vector3(s, s, 1f);
                    break;
                case MenuHoverEffect.FloatLift:
                    el.Scale = new Vector3(MathF.Min(1.12f, s), MathF.Min(1.12f, s), 1f);
                    el.Translation = new Vector3(0, -3.5f, 0);
                    break;
                case MenuHoverEffect.NeonPulse:
                    el.Scale = new Vector3(s, s, 1f);
                    el.Opacity = 1.0;
                    break;
                case MenuHoverEffect.MagneticGlow:
                    el.Scale = new Vector3(s * 1.03f, s * 1.03f, 1f);
                    el.Translation = new Vector3(0, -2f, 0);
                    break;
            }
        };

        el.PointerExited += (_, _) =>
        {
            el.Scale = Vector3.One;
            el.Translation = Vector3.Zero;
            el.Opacity = 1.0;
        };

        el.PointerPressed += (_, _) =>
        {
            var cfg = getSettings();
            if (cfg.MenuClickEffect == MenuClickEffect.None) return;

            switch (cfg.MenuClickEffect)
            {
                case MenuClickEffect.MicroPress:
                    el.Scale = new Vector3(0.90f, 0.90f, 1f);
                    break;
                case MenuClickEffect.Bounce:
                    el.Scale = new Vector3(0.86f, 0.86f, 1f);
                    el.Translation = new Vector3(0, 2f, 0);
                    break;
                case MenuClickEffect.NeonFlash:
                    el.Opacity = 0.65;
                    el.Scale = new Vector3(0.94f, 0.94f, 1f);
                    break;
            }
        };

        el.PointerReleased += (_, _) =>
        {
            var cfg = getSettings();
            if (cfg.MenuClickEffect == MenuClickEffect.Bounce)
            {
                el.Translation = new Vector3(0, -3f, 0);
                el.Scale = new Vector3(1.10f, 1.10f, 1f);
                el.DispatcherQueue?.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                {
                    el.Translation = Vector3.Zero;
                    el.Scale = Vector3.One;
                });
            }
            else
            {
                el.Scale = Vector3.One;
                el.Translation = Vector3.Zero;
                el.Opacity = 1.0;
            }
        };
    }

    public static async void AnimateInlineTrayItems(IList<UIElement> items, AppSettings cfg)
    {
        if (items == null || items.Count == 0 || cfg.InlineTrayAnimation == InlineTrayAnimation.Instant)
            return;

        double speed = Math.Clamp(cfg.MenuAnimationSpeed, 0.4, 2.0);
        var dur = TimeSpan.FromMilliseconds(Math.Clamp(115.0 / speed, 50, 260));

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            item.OpacityTransition = new ScalarTransition { Duration = dur };
            item.TranslationTransition = new Vector3Transition { Duration = dur };
            item.ScaleTransition = new Vector3Transition { Duration = dur };
            item.Opacity = 0.0;
            item.Translation = new Vector3(-10, 0, 0);
            item.Scale = new Vector3(0.90f, 0.90f, 1f);
        }

        if (cfg.InlineTrayAnimation == InlineTrayAnimation.SmoothSlide)
        {
            await Task.Delay(8);
            foreach (var item in items)
            {
                item.Opacity = 1.0;
                item.Translation = Vector3.Zero;
                item.Scale = Vector3.One;
            }
        }
        else
        {
            int staggerMs = (int)Math.Clamp(14.0 / speed, 6, 28);
            foreach (var item in items)
            {
                item.Opacity = 1.0;
                item.Translation = Vector3.Zero;
                item.Scale = Vector3.One;
                await Task.Delay(staggerMs);
            }
        }
    }
}

