namespace LaFinca.Vehicles
{
    // The six-band gradation replacing the binary ramp/wall classification. Ordered flattest to steepest — comparisons
    // (previousBand <= candidateBand) in SlopeBandClassifier rely on this ordering, do not renumber without checking
    // there.
    public enum SlopeBand
    {
        Flat = 0,
        GentleRamp = 1,
        Ramp = 2,
        SteepRamp = 3,
        NonDriveable = 4,
        Wall = 5
    }
}
