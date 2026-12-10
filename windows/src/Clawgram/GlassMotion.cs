using System;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace Clawgram;

public static class GlassMotion
{
	private static bool On => Theme.IsGlass;

	public static void PopIn(FrameworkElement element, int delayMs = 0)
	{
		if (!On)
		{
			return;
		}
		element.Loaded += (object _, RoutedEventArgs _) =>
		{
			try
			{
				Visual elementVisual = ElementCompositionPreview.GetElementVisual(element);
				Compositor compositor = elementVisual.Compositor;
				elementVisual.CenterPoint = new Vector3((float)element.ActualWidth / 2f, (float)element.ActualHeight / 2f, 0f);
				elementVisual.Scale = new Vector3(0.4f, 0.4f, 1f);
				elementVisual.Opacity = 0f;
				SpringVector3NaturalMotionAnimation springVector3NaturalMotionAnimation = compositor.CreateSpringVector3Animation();
				springVector3NaturalMotionAnimation.InitialValue = new Vector3(0.4f, 0.4f, 1f);
				springVector3NaturalMotionAnimation.FinalValue = Vector3.One;
				springVector3NaturalMotionAnimation.DampingRatio = 0.55f;
				springVector3NaturalMotionAnimation.Period = TimeSpan.FromMilliseconds(55L);
				springVector3NaturalMotionAnimation.DelayTime = TimeSpan.FromMilliseconds(delayMs);
				ScalarKeyFrameAnimation scalarKeyFrameAnimation = compositor.CreateScalarKeyFrameAnimation();
				scalarKeyFrameAnimation.InsertKeyFrame(0f, 0f);
				scalarKeyFrameAnimation.InsertKeyFrame(1f, 1f);
				scalarKeyFrameAnimation.Duration = TimeSpan.FromMilliseconds(220L);
				scalarKeyFrameAnimation.DelayTime = TimeSpan.FromMilliseconds(delayMs);
				scalarKeyFrameAnimation.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
				elementVisual.StartAnimation("Scale", springVector3NaturalMotionAnimation);
				elementVisual.StartAnimation("Opacity", scalarKeyFrameAnimation);
			}
			catch (Exception)
			{
			}
		};
	}

	public static void Reveal(UIElement element)
	{
		try
		{
			if (!On)
			{
				ElementCompositionPreview.SetImplicitShowAnimation(element, null);
				ElementCompositionPreview.SetImplicitHideAnimation(element, null);
				return;
			}
			Compositor compositor = ElementCompositionPreview.GetElementVisual(element).Compositor;
			ScalarKeyFrameAnimation scalarKeyFrameAnimation = compositor.CreateScalarKeyFrameAnimation();
			scalarKeyFrameAnimation.Target = "Opacity";
			scalarKeyFrameAnimation.InsertKeyFrame(0f, 0f);
			scalarKeyFrameAnimation.InsertKeyFrame(1f, 1f);
			scalarKeyFrameAnimation.Duration = TimeSpan.FromMilliseconds(260L);
			Vector3KeyFrameAnimation vector3KeyFrameAnimation = compositor.CreateVector3KeyFrameAnimation();
			vector3KeyFrameAnimation.Target = "Translation";
			vector3KeyFrameAnimation.InsertKeyFrame(0f, new Vector3(0f, -8f, 0f));
			vector3KeyFrameAnimation.InsertKeyFrame(1f, Vector3.Zero, compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.9f), new Vector2(0.3f, 1f)));
			vector3KeyFrameAnimation.Duration = TimeSpan.FromMilliseconds(320L);
			CompositionAnimationGroup compositionAnimationGroup = compositor.CreateAnimationGroup();
			compositionAnimationGroup.Add(scalarKeyFrameAnimation);
			compositionAnimationGroup.Add(vector3KeyFrameAnimation);
			ScalarKeyFrameAnimation scalarKeyFrameAnimation2 = compositor.CreateScalarKeyFrameAnimation();
			scalarKeyFrameAnimation2.Target = "Opacity";
			scalarKeyFrameAnimation2.InsertKeyFrame(1f, 0f);
			scalarKeyFrameAnimation2.Duration = TimeSpan.FromMilliseconds(160L);
			ElementCompositionPreview.SetIsTranslationEnabled(element, value: true);
			ElementCompositionPreview.SetImplicitShowAnimation(element, compositionAnimationGroup);
			ElementCompositionPreview.SetImplicitHideAnimation(element, scalarKeyFrameAnimation2);
		}
		catch (Exception)
		{
		}
	}

	public static void Shimmer(FrameworkElement element)
	{
		if (!On)
		{
			return;
		}
		element.Loaded += (object _, RoutedEventArgs _) =>
		{
			try
			{
				Visual elementVisual = ElementCompositionPreview.GetElementVisual(element);
				ScalarKeyFrameAnimation scalarKeyFrameAnimation = elementVisual.Compositor.CreateScalarKeyFrameAnimation();
				scalarKeyFrameAnimation.InsertKeyFrame(0f, 0.45f);
				scalarKeyFrameAnimation.InsertKeyFrame(0.5f, 1f);
				scalarKeyFrameAnimation.InsertKeyFrame(1f, 0.45f);
				scalarKeyFrameAnimation.Duration = TimeSpan.FromMilliseconds(1400L);
				scalarKeyFrameAnimation.IterationBehavior = AnimationIterationBehavior.Forever;
				elementVisual.StartAnimation("Opacity", scalarKeyFrameAnimation);
			}
			catch (Exception)
			{
			}
		};
	}
}
