using System.Runtime.CompilerServices;

// The suites drive the rules, the census and the hub layout directly.
[assembly: InternalsVisibleTo("LaFinca.Vehicles.Editor.Tests.EditMode")]
[assembly: InternalsVisibleTo("LaFinca.Vehicles.InputSystem.Editor.Tests.EditMode")]
[assembly: InternalsVisibleTo("LaFinca.Vehicles.CombatKit.Editor.Tests.EditMode")]
[assembly: InternalsVisibleTo("LaFinca.Vehicles.CombatKit.InputSystem.Editor.Tests.EditMode")]
// The PRO Editor tests, like the add-on Editor tests above.
[assembly: InternalsVisibleTo("LaFinca.Vehicles.Pro.Editor.Tests.EditMode")]
