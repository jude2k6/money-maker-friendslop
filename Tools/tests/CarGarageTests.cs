// Tests for the code between the real car and the garage rules: copying damage both ways, and grip on loose ground.
using System;
using System.Linq;
using System.Text.Json;
using Downhill.Cars;
using Downhill.Rules;
using Downhill.Rules.Garage;
using Downhill.Rules.Mountain;

static class CarGarageTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static string Json(object o) => JsonSerializer.Serialize(o, new JsonSerializerOptions { IncludeFields = true });

    static CarDamageState Crashed(CarPanels panels) => new CarDamageState
    {
        axleBend = -0.4f, steeringJam = 0.7f, brakeFade = 0.25f, loosePanels = panels,
        wheelLoose = new[] { 0.1f, 1f, 0f, 0.6f }, wheelDetached = new[] { false, true, false, false },
    };

    public static int Run()
    {
        DamageBothWays();
        PanelsAndTheBill();
        LooseGround();
        return failures;
    }

    static void DamageBothWays()
    {
        Console.WriteLine("Copying damage between car and garage");
        bool same = true;
        for (int panels = 0; panels <= (int)CarPanels.All; panels++)
        {
            var car = Crashed((CarPanels)panels);
            var garage = new CarDamageSummary();
            var back = new CarDamageState { loosePanels = CarPanels.All, axleBend = 1f };
            CarDamageCopy.ToSummary(car, garage);
            CarDamageCopy.ToCar(garage, back);
            same &= Json(car) == Json(back);
        }
        Check(same, "car to garage to another car is identical, whichever panels are loose");

        var record = new CarDamageSummary
        {
            axleBend = 0.3f, steeringJam = -0.2f, brakeFade = 0.9f, windshieldSmashed = 0.7f, doorLoose = 0.35f, totalled = true,
            loosePanels = (byte)(CarPanels.RightDoor | CarPanels.Boot),
            wheelLoose = new[] { 0f, 0.2f, 1f, 0f }, wheelDetached = new[] { false, false, true, false },
        };
        string before = Json(record);
        var driven = new CarDamageState();
        CarDamageCopy.ToCar(record, driven);
        Check(Json(record) == before, "copying to the car leaves the garage's record alone");
        CarDamageCopy.ToSummary(driven, record);
        Check(Json(record) == before, "garage to car and back is identical, windshield and wreck included");

        driven.wheelLoose[0] = 0.5f;
        Check(record.wheelLoose[0] == 0f, "the two never share an array");

        CarDamageCopy.ToSummary(new CarDamageState { axleBend = float.NaN, steeringJam = -9f, brakeFade = -1f, wheelLoose = null, wheelDetached = null }, record);
        Check(record.axleBend == 0f && record.steeringJam == -1f && record.brakeFade == 0f && record.wheelLoose.All(l => l == 0f), "bad numbers are pulled into range");
    }

    static void PanelsAndTheBill()
    {
        Console.WriteLine("Loose panels and the bill");
        var rules = new GarageRules(new GarageConfig(), new RunGarage());
        var player = new PlayerGarage();
        var wallet = new Wallet(10000);
        var car = new CarDamageState { loosePanels = CarPanels.All };
        GarageResult Fix(GaragePlace place)
        {
            int total = rules.QuoteRepair(player, place).total;
            return rules.Repair(player, place, new[] { new RepairShare(wallet, total) });
        }

        CarDamageCopy.ToSummary(car, player.damage);
        Check(player.damage.doorLoose == 1f, "every panel loose is the full price");
        Check(Fix(GaragePlace.Camp) == GarageResult.Ok && player.damage.doorLoose > 0f && player.damage.doorLoose < 1f, "a camp patches it up in part");
        float patched = player.damage.doorLoose;
        CarDamageCopy.ToCar(player.damage, car);
        CarDamageCopy.ToSummary(car, player.damage);
        Check(player.damage.doorLoose == patched && Fix(GaragePlace.Camp) == GarageResult.NothingToRepair, "driving on without a crash isn't billed again at the next camp");
        Check(Fix(GaragePlace.Base) == GarageResult.Ok, "the base finishes the job");
        CarDamageCopy.ToCar(player.damage, car);
        Check(car.loosePanels == CarPanels.None && player.damage.loosePanels == 0, "and every panel is shut");

        car.loosePanels = CarPanels.Bonnet;
        CarDamageCopy.ToSummary(car, player.damage);
        float one = player.damage.doorLoose;
        car.loosePanels |= CarPanels.LeftDoor;
        CarDamageCopy.ToSummary(car, player.damage);
        Check(one > 0f && player.damage.doorLoose > one, "a lone bonnet can be repaired, and another crash adds to the bill");
        car.Repair();
        CarDamageCopy.ToSummary(car, player.damage);
        Check(player.damage.doorLoose == 0f, "a car with nothing loose clears it");

        CarDamageCopy.ToCar(new CarDamageSummary { doorLoose = 0.5f }, car);
        Check(car.loosePanels != CarPanels.None, "a loose door with no panel named still shows on the car");
    }

    static void LooseGround()
    {
        Console.WriteLine("Grip on loose ground");
        var config = new GarageConfig();
        float Grip(Surface s, CarBuild b) => SurfaceGrip.On(s, config.Stats(b, new CarBuildStats()).looseSurfaceGrip);
        CarBuild stock = default, big = stock.With(ModKind.BigTires), rear = stock.With(ModKind.RearBallast);
        Check(Grip(Surface.Trail, stock) == 1f && Grip(Surface.Trail, big) == 1f && Grip(Surface.Trail, rear) == 1f, "mods change nothing on the trail");
        Check(Grip(Surface.Scree, stock) < Grip(Surface.Grass, stock) && Grip(Surface.Grass, stock) < 1f, "scree is worse than grass, and both slip");
        Check(Grip(Surface.Scree, big) > Grip(Surface.Scree, stock) && Grip(Surface.Scree, rear) < Grip(Surface.Scree, stock), "big tires help on scree and rear ballast hurts");
        Check(Enum.GetValues(typeof(Surface)).Cast<Surface>().All(s => Grip(s, big) <= 1f), "nothing off the trail beats it");
        float bigTires = config.Stats(big, new CarBuildStats()).looseSurfaceGrip;
        Check(Enum.GetValues(typeof(Surface)).Cast<Surface>().All(s => SurfaceGrip.On(s, 1f, icy: true) < SurfaceGrip.On(s, 1f)), "ice makes every surface worse");
        Check(SurfaceGrip.On(Surface.Trail, bigTires, icy: true) > SurfaceGrip.On(Surface.Trail, 1f, icy: true), "big tires help on an icy trail");
    }
}
