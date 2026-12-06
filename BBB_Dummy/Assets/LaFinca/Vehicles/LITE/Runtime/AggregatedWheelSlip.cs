using UnityEngine;

namespace LaFinca.Vehicles
{
    /// <summary>
    /// Alongside the existing GetMaxSidewaysSlip/GetAggregatedWheelSlip APIs, which stay untouched (/).
    /// </summary>
    public readonly struct AggregatedWheelSlip
    {
        public AggregatedWheelSlip(float maxAbsForwardSlip, float maxAbsSidewaysSlip, float signedMaxSidewaysSlip)
        {
            MaxAbsForwardSlip = Mathf.Max(0f, maxAbsForwardSlip);
            MaxAbsSidewaysSlip = Mathf.Max(0f, maxAbsSidewaysSlip);
            SignedMaxSidewaysSlip = signedMaxSidewaysSlip;
        }

        public float MaxAbsForwardSlip { get; }
        public float MaxAbsSidewaysSlip { get; }

        /// <summary>
        /// The sideways slip value with the largest absolute magnitude, sign preserved.
        /// The sign carries the slide direction the dutch angle leans with.
        /// </summary>
        public float SignedMaxSidewaysSlip { get; }

        public static AggregatedWheelSlip Empty => new(0f, 0f, 0f);

        /// <summary>
        /// Pure fold step: includes one grounded wheel's hit values into the running
        /// aggregate. Kept static and allocation-free so the aggregation rule is testable
        /// without a physics-stepped WheelCollider.
        /// </summary>
        internal AggregatedWheelSlip Include(float forwardSlip, float sidewaysSlip)
        {
            var absForward = Mathf.Abs(forwardSlip);
            var absSideways = Mathf.Abs(sidewaysSlip);
            var signedSideways = absSideways > Mathf.Abs(SignedMaxSidewaysSlip)
                ? sidewaysSlip
                : SignedMaxSidewaysSlip;
            return new AggregatedWheelSlip(
                Mathf.Max(MaxAbsForwardSlip, absForward),
                Mathf.Max(MaxAbsSidewaysSlip, absSideways),
                signedSideways);
        }
    }
}
