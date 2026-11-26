using System;
using UnityEngine;

namespace Anvelop.Components.Samples
{
    [Serializable]
    public sealed class InspectorAppearanceComponent : IComponent, IComponentGroup, IComponentOrder
    {
        [SerializeField] private Color _color = new Color(0.2f, 0.7f, 1f, 0.8f);
        [SerializeField] private Color32 _color32 = new Color32(255, 128, 32, 255);
        [SerializeField, ColorUsage(true, true)] private Color _hdrColor = new Color(2f, 0.5f, 0.1f, 1f);
        [SerializeField] private AnimationCurve _curve = AnimationCurve.EaseInOut(0, 0, 1, 1);
        [SerializeField] private Gradient _gradient = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(Color.blue, 0), new GradientColorKey(Color.yellow, 1) },
            alphaKeys = new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0.5f, 1) }
        };
        [SerializeField, Range(0, 1)] private float _opacity = 0.75f;

        public string Group => "Inspector preview";
        public int Order => 30;
    }
}
