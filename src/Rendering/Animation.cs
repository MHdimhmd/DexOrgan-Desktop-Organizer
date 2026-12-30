using System;

namespace DexOrgan
{
    internal sealed class Spring
    {
        public float Value;
        public float Velocity;
        public float Target;

        public Spring(float value)
        {
            Value = value;
            Target = value;
        }

        public void Snap()
        {
            Value = Target;
            Velocity = 0;
        }

        public bool Moving
        {
            get { return Math.Abs(Target - Value) > 0.001f || Math.Abs(Velocity) > 0.001f; }
        }

        /// <summary>One frame. Returns false once at rest.</summary>
        public bool Step()
        {
            if (!Moving) { Snap(); return false; }
            Velocity = (Velocity + (Target - Value) * 0.16f) * 0.74f;
            Value += Velocity;
            return true;
        }
    }
}
