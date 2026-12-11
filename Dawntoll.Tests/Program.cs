using Dawntoll.Tests;

Dawntoll.Tests.Checks.World.WildlifeChecks.Register();
Dawntoll.Tests.Checks.World.FlightChecks.Register();
Dawntoll.Tests.Checks.Gameplay.CompanionsChecks.Register();
Dawntoll.Tests.Checks.Combat.FaunaChecks.Register();
Dawntoll.Tests.Checks.World.LandscapeChecks.Register();
Dawntoll.Tests.Checks.Network.ConnectionsChecks.Register();
Dawntoll.Tests.Checks.Combat.MovementChecks.Register();
Dawntoll.Tests.Checks.Combat.WeaponsChecks.Register();
Dawntoll.Tests.Checks.Gameplay.InventoryChecks.Register();
Dawntoll.Tests.Checks.Gameplay.ConsumablesChecks.Register();
Dawntoll.Tests.Checks.Gameplay.VoyagesChecks.Register();
Dawntoll.Tests.Checks.Combat.BodiesChecks.Register();

Dawntoll.Tests.Checks.World.WateringChecks.Register();

var checks = CheckSuite.Checks;
var failures = 0;
foreach (var check in checks)
{
    try { await check.Run(); Console.WriteLine($"PASS {check.Name}"); }
    catch (Exception error) { failures++; Console.Error.WriteLine($"FAIL {check.Name}: {error}"); }
}
Console.WriteLine($"{checks.Count - failures}/{checks.Count} passed");
return failures == 0 ? 0 : 1;
