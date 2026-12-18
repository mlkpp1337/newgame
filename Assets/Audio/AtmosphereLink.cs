using System;
using System.Globalization;
using System.Reflection;
using Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameAudio
{
    public enum AtmosState {Day, Dusk, Night}

    // Read-only view of the atmosphere system for the audio layer.
    // Source: Game.Atmosphere.AtmosphereDirector.Instance with Anomaly (0..1) and State (Day, Dusk, Night), as given in
    // the task brief. That class lives in Assets/Game and was not pushed yet when this was written, so it is found by
    // name at run time instead of referenced: this compiles with or without it, and picks it up as soon as it exists.
    // Once it is merged, the reflection can be swapped for direct calls in Bind/Poll below (the only place it is read).
    //
    // Without the director (until it lands, or in NetTest) a local test source stands in, mirroring the brief's
    // controls: "-anomaly 0.6" on the command line, F10 steps the anomaly 0 → 0.3 → 0.8 → 0, F9 steps Day → Dusk → Night.
    // These keys are read only while there is no director, so they never clash with its own F9/F10.
    public static class AtmosphereLink
    {
        public const string DirectorType = "Game.Atmosphere.AtmosphereDirector";

        static Type type;
        static PropertyInfo instanceProp, anomalyProp, stateProp;
        static FieldInfo instanceField, anomalyField, stateField;
        static bool looked;

        static float localAnomaly;
        static AtmosState localState = AtmosState.Dusk;
        static bool argRead;

        public static float Anomaly {get; private set;}
        public static AtmosState State {get; private set;} = AtmosState.Dusk;
        // True when the values come from the live AtmosphereDirector, false for the local test source.
        public static bool FromDirector {get; private set;}
        public static bool DirectorTypeFound => Resolve() != null;

        public static event Action<string> Changed;

        // Called once per frame by AnomalyAudio.
        public static void Poll()
        {
            float anomaly;
            AtmosState state;
            object director = Resolve() != null ? ReadInstance() : null;
            if (director != null)
            {
                anomaly = ReadFloat(director);
                state = ReadState(director);
                FromDirector = true;
            }
            else
            {
                ReadLocalControls();
                anomaly = localAnomaly;
                state = localState;
                FromDirector = false;
            }
            anomaly = Mathf.Clamp01(float.IsNaN(anomaly) ? 0 : anomaly);
            bool changed = Mathf.Abs(anomaly - Anomaly) > .05f || state != State || (anomaly == 0) != (Anomaly == 0);
            Anomaly = anomaly;
            State = state;
            if (changed) Changed?.Invoke(Describe());
        }

        public static string Describe() => FormattableString.Invariant(
            $"anomaly {Anomaly:0.00}, state {State}, source {(FromDirector ? "AtmosphereDirector" : type != null ? "local (director not running)" : "local (no AtmosphereDirector in build)")}");

        // Used by the editor check with a stand-in class shaped like the brief describes.
        public static void Bind(Type directorType)
        {
            looked = true;
            type = directorType;
            instanceProp = anomalyProp = stateProp = null;
            instanceField = anomalyField = stateField = null;
            if (type == null) return;
            const BindingFlags S = BindingFlags.Public | BindingFlags.Static, I = BindingFlags.Public | BindingFlags.Instance;
            instanceProp = type.GetProperty("Instance", S);
            instanceField = instanceProp == null ? type.GetField("Instance", S) : null;
            anomalyProp = type.GetProperty("Anomaly", I);
            anomalyField = anomalyProp == null ? type.GetField("Anomaly", I) : null;
            stateProp = type.GetProperty("State", I);
            stateField = stateProp == null ? type.GetField("State", I) : null;
            if ((instanceProp == null && instanceField == null) || (anomalyProp == null && anomalyField == null))
            {
                Debug.LogWarning($"ANOMALY {DirectorType} found but without Instance/Anomaly; using the local test source");
                type = null;
            }
        }

        // For tests: forget the binding and the local values.
        public static void Reset()
        {
            looked = false;
            type = null;
            localAnomaly = 0;
            localState = AtmosState.Dusk;
            argRead = false;
            Anomaly = 0;
            State = AtmosState.Dusk;
            FromDirector = false;
        }

        public static void SetLocal(float anomaly, AtmosState state)
        {
            argRead = true;
            localAnomaly = Mathf.Clamp01(anomaly);
            localState = state;
        }

        static Type Resolve()
        {
            if (looked) return type;
            Type found = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                found = assembly.GetType(DirectorType, false);
                if (found != null) break;
            }
            Bind(found);
            return type;
        }

        static object ReadInstance()
        {
            try
            {
                var value = instanceProp != null ? instanceProp.GetValue(null) : instanceField.GetValue(null);
                // A destroyed UnityEngine.Object compares equal to null only through its own operator.
                if (value is UnityEngine.Object o && !o) return null;
                return value;
            }
            catch (Exception) {return null;}
        }

        static float ReadFloat(object director)
        {
            var value = anomalyProp != null ? anomalyProp.GetValue(director) : anomalyField.GetValue(director);
            return Convert.ToSingle(value, CultureInfo.InvariantCulture);
        }

        static AtmosState ReadState(object director)
        {
            if (stateProp == null && stateField == null) return AtmosState.Dusk;
            var value = stateProp != null ? stateProp.GetValue(director) : stateField.GetValue(director);
            return Enum.TryParse(value?.ToString(), true, out AtmosState s) ? s : AtmosState.Dusk;
        }

        static void ReadLocalControls()
        {
            if (!argRead)
            {
                argRead = true;
                string arg = NetSession.Arg("-anomaly");
                if (!string.IsNullOrEmpty(arg) && float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out float a))
                    localAnomaly = Mathf.Clamp01(a);
                string st = NetSession.Arg("-atmos-state");
                if (!string.IsNullOrEmpty(st) && Enum.TryParse(st, true, out AtmosState s)) localState = s;
            }
            var k = Keyboard.current;
            if (k == null || !PlayerNet.Local) return;
            if (k.f10Key.wasPressedThisFrame) localAnomaly = localAnomaly < .15f ? .3f : localAnomaly < .55f ? .8f : 0;
            if (k.f9Key.wasPressedThisFrame) localState = (AtmosState)(((int)localState + 1) % 3);
        }
    }
}
