#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;

namespace Downhill.Controls
{
    /// <summary>
    /// Shapes the gamepad stick's steering by <see cref="DriverControls.SteerCurve"/>, so small
    /// stick movements give fine control. A processor on the binding rather than maths after
    /// reading the action, because the Steer action also carries the D-pad and keys, which should
    /// stay linear, and a processor follows the binding when the player rebinds it.
    /// </summary>
    public class SteerCurveProcessor : InputProcessor<float>
    {
        public const string Name = "downhillSteerCurve";

        /// <summary>Must run before any binding that uses it is resolved. Registering again is harmless.</summary>
        public static void Register() => InputSystem.RegisterProcessor<SteerCurveProcessor>(Name);

        public override float Process(float value, InputControl control) => DriveMath.ShapeSteer(value, DriverControls.SteerCurve);
    }
}
#endif
