namespace LaFinca.Vehicles
{
    /// <summary>
    /// Documentation addresses used by the components' <c>[HelpURL]</c> and by the Inspector links.
    /// </summary>
    /// <remarks>
    /// Every address is built from <see cref="BaseUrl"/>. Page names are stable and only ever appended.
    /// </remarks>
    public static class VehicleDocumentationLinks
    {
        /// <summary>Base address of the online documentation pages the components' help buttons open.</summary>
        public const string BaseUrl = "https://docs.lafinca-vehicles.invalid/";

        public const string MidgardDriveVehicle = BaseUrl + "components/midgard-drive-vehicle";
        public const string WheelColliderVehicleMotor = BaseUrl + "components/wheel-collider-vehicle-motor";
        public const string VehicleWheelBinding = BaseUrl + "components/vehicle-wheel-binding";
        public const string VehicleMountPoint = BaseUrl + "components/vehicle-mount-point";
        public const string VehicleSurfaceAuthoring = BaseUrl + "components/vehicle-surface-authoring";
        public const string VehicleDefinition = BaseUrl + "assets/vehicle-definition";
        public const string VehicleDriftProfile = BaseUrl + "assets/drift-profile";
        public const string SurfaceProfileDefinition = BaseUrl + "assets/surface-profile";
        public const string SlopeThresholdDefinition = BaseUrl + "assets/slope-thresholds";
        public const string InputSystemIntegration = BaseUrl + "modules/input-system";
        public const string TerrainIntegration = BaseUrl + "modules/terrain";
        public const string CombatKit = BaseUrl + "modules/combat-kit";
        public const string Validation = BaseUrl + "inspector/validation";
        // The PRO tier's pages (appended).
        public const string Pro = BaseUrl + "pro";
        public const string VehicleSurfaceResponse = BaseUrl + "pro/vehicle-surface-response";
        public const string VehicleAdvancedSuspension = BaseUrl + "pro/vehicle-advanced-suspension";
        public const string VehicleWheelSuspensionOverride = BaseUrl + "pro/vehicle-wheel-suspension-override";
        // The PRO driving features.
        public const string VehicleDrivetrain = BaseUrl + "pro/vehicle-drivetrain";
        public const string VehicleDrivetrainProfile = BaseUrl + "pro/drivetrain-profile";
        public const string VehicleDrivingAssists = BaseUrl + "pro/vehicle-driving-assists";
        public const string VehicleBoost = BaseUrl + "pro/vehicle-boost";
        public const string VehicleCruiseControl = BaseUrl + "pro/vehicle-cruise-control";
        public const string VehicleLights = BaseUrl + "pro/vehicle-lights";
        public const string VehicleEngineAudio = BaseUrl + "pro/vehicle-engine-audio";
        public const string VehicleTyreAudio = BaseUrl + "pro/vehicle-tyre-audio";
        public const string VehicleImpactAudio = BaseUrl + "pro/vehicle-impact-audio";
        public const string VehicleHorn = BaseUrl + "pro/vehicle-horn";
        public const string VehicleWheelEffects = BaseUrl + "pro/vehicle-wheel-effects";
        public const string VehicleCameraRig = BaseUrl + "pro/vehicle-camera-rig";
        public const string VehicleHandlingBalance = BaseUrl + "pro/vehicle-handling-balance";
        public const string VehicleRumble = BaseUrl + "pro/vehicle-rumble";
        public const string VehicleAirControl = BaseUrl + "pro/vehicle-air-control";
        public const string VehicleSetupSwitcher = BaseUrl + "pro/vehicle-setup-switcher";
        public const string VehicleExhaustPops = BaseUrl + "pro/vehicle-exhaust-pops";
        public const string VehicleDirt = BaseUrl + "pro/vehicle-dirt";
        public const string VehicleBoostEffects = BaseUrl + "pro/vehicle-boost-effects";
        public const string VehicleSteeringFeel = BaseUrl + "pro/vehicle-steering-feel";
        public const string ProInputSystemIntegration = BaseUrl + "pro/input-system";
    }
}
