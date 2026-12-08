using System;
using UnityEngine;

namespace DPT.Core.Editor
{
    public enum PenPressureMode
    {
        Strength,
        Radius,
        Both
    }

    public interface IPenPressureSettings
    {
        bool EnablePenPressure { get; }
        PenPressureMode PressureMode { get; }
        float MinPressure { get; }
        float Radius { get; set; }
        float Strength { get; set; }
    }

    public static class DPT_PenInputUtility
    {
        public static float EvaluatePressure(Event e, float minFloor = 0.05f, float curveExponent = 1.0f)
        {
            if (e == null) return 1.0f;

            if (e.pointerType != PointerType.Pen && e.pressure < 0.001f)
            {
                return 1.0f;
            }

            float raw = e.pressure > 0.0001f ? e.pressure : 1.0f;
            float shaped = Mathf.Pow(Mathf.Clamp01(raw), Mathf.Max(0.1f, curveExponent));
            return Mathf.Lerp(minFloor, 1.0f, shaped);
        }

        public static bool IsEraser(Event e)
        {
            return e != null && e.pointerType == PointerType.Pen && (e.button == 1 || (e.modifiers & EventModifiers.Alt) != 0);
        }

        public static PressureScope<T> CreateScope<T>(T settings, Event e, float curveExponent = 1.0f) where T : class, IPenPressureSettings
        {
            return new PressureScope<T>(settings, e, curveExponent);
        }

        public readonly struct PressureScope<T> : IDisposable where T : class, IPenPressureSettings
        {
            private readonly T _settings;
            private readonly float _originalRadius;
            private readonly float _originalStrength;

            public PressureScope(T settings, Event e, float curveExponent = 1.0f)
            {
                _settings = settings;

                if (settings == null)
                {
                    _originalRadius = 0f;
                    _originalStrength = 0f;
                    return;
                }

                _originalRadius = settings.Radius;
                _originalStrength = settings.Strength;

                if (!settings.EnablePenPressure || e == null || (e.pointerType != PointerType.Pen && e.pressure < 0.001f))
                {
                    return;
                }

                float pressure = EvaluatePressure(e, settings.MinPressure, curveExponent);

                if (settings.PressureMode is PenPressureMode.Strength or PenPressureMode.Both)
                {
                    settings.Strength = _originalStrength * pressure;
                }

                if (settings.PressureMode is PenPressureMode.Radius or PenPressureMode.Both)
                {
                    settings.Radius = Mathf.Max(0.1f, _originalRadius * pressure);
                }
            }

            public void Dispose()
            {
                if (_settings != null)
                {
                    _settings.Radius = _originalRadius;
                    _settings.Strength = _originalStrength;
                }
            }
        }
    }
}