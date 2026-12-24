// Tests for saving a run (Assets/Scripts/Rules/Run/RunSave.cs and RunSaveFile.cs) and for players coming back to it.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Downhill.Radio;
using Downhill.Rules;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;

static class SaveTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static readonly double[] DriveTimes = { 240, 200, 280 };
    static readonly DateTime Then = new DateTime(2026, 12, 24, 18, 30, 5, DateTimeKind.Utc);

    public static int Run()
    {
        failures = 0;
        EveryField();
        ModsLyingAtTheGarage();
        OldFile();
        Refusals();
        RandomRuns();
        Files();
        Seats();
        ComingBack();
        Voices();
        return failures;
    }

    // ---------- Every field ----------

    /// <summary>
    /// What isn't saved, and why that is fine. Think before adding to it: the point of these tests is that a new field
    /// nobody thought of shows up here.
    /// </summary>
    static readonly HashSet<string> notSaved = new HashSet<string>
    {
        "RunState.config", "TeamRun.rules", // prices and rules belong to the build
        "RunState.stageSeconds", "CargoItem.roadSeconds", "CargoItem.escortSeconds", // clocks of a stage, and nobody is on one
        "Seat.launch", "Seat.taken", "Seat.client", "Seat.asked", // about a connection
    };

    const BindingFlags AllFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static IEnumerable<FieldInfo> FieldsOf(Type type) => type.GetFields(AllFields).Where(f => !notSaved.Contains($"{type.Name}.{f.Name}"));

    /// <summary>
    /// Something of this type with nothing in it left at its default. What it is depends only on where it is, so a new
    /// field changes nothing about the others.
    /// </summary>
    static object Filled(Type type, string path, object current = null)
    {
        uint hash = 2166136261;
        foreach (char c in path) hash = (hash ^ c) * 16777619;
        int number = (int)(hash % 120) + 1;
        if (type == typeof(bool)) return true;
        if (type == typeof(string)) return "text" + number;
        if (type == typeof(float)) return number + 0.25f;
        if (type.IsEnum) return Enum.GetValues(type).Cast<object>().Last();
        if (type.IsPrimitive) return Convert.ChangeType(number, type);
        if (type.IsArray)
        {
            var array = Array.CreateInstance(type.GetElementType(), current is Array a && a.Length > 0 ? a.Length : 3);
            for (int i = 0; i < array.Length; i++) array.SetValue(Filled(type.GetElementType(), path + i), i);
            return array;
        }
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
        {
            var list = (IList)Activator.CreateInstance(type);
            for (int i = 0; i < 2; i++) list.Add(Filled(type.GetGenericArguments()[0], path + i));
            return list;
        }
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>))
        {
            var map = (IDictionary)Activator.CreateInstance(type);
            for (int i = 0; i < 2; i++) map.Add(i, Filled(type.GetGenericArguments()[1], path + i)); // by player id
            return map;
        }
        if (!type.IsClass) throw new NotSupportedException($"SaveTests can't fill a {type}. Teach it to.");
        return Fill(Activator.CreateInstance(type, nonPublic: true), path);
    }

    static object Fill(object made, string path)
    {
        foreach (var field in FieldsOf(made.GetType())) field.SetValue(made, Filled(field.FieldType, path + "." + field.Name, field.GetValue(made)));
        return made;
    }

    /// <summary>Every field of every part, in words.</summary>
    static string Dump(object o)
    {
        if (o == null) return "null";
        var type = o.GetType();
        if (o is string || type.IsPrimitive || type.IsEnum) return FormattableString.Invariant($"{o}");
        if (o is IDictionary map) return "{" + string.Join(",", map.Keys.Cast<object>().Select(k => Dump(k) + ":" + Dump(map[k]))) + "}";
        if (o is IEnumerable all) return "[" + string.Join(",", all.Cast<object>().Select(Dump)) + "]";
        return type.Name + "(" + string.Join(",", FieldsOf(type).Select(f => f.Name + "=" + Dump(f.GetValue(o)))) + ")";
    }

    /// <summary>A run with everything in it set to something.</summary>
    static TeamRun FilledRun()
    {
        var run = (TeamRun)Fill(new TeamRun(RunMode.Season, 1, new[] { 0 }), "");
        for (int i = 0; i < 2; i++) run.state.players[i].id = i;
        return run;
    }

    /// <summary>The same, with only as much changed as it takes to be a run at the garage.</summary>
    static TeamRun FilledGarageRun()
    {
        var run = FilledRun();
        run.state.mode = RunMode.Endless;
        run.state.phase = RunPhase.Garage;
        run.state.firedReason = FiredReason.None;
        foreach (var p in run.state.players) p.ride = Ride.Loaner; // hasLoaner is on
        foreach (var c in run.state.cargo.Concat(run.state.board)) c.typeId = "piano";
        int id = 0;
        foreach (var m in run.garages.Values.SelectMany(g => g.fitted.Concat(g.shed)).Concat(run.garage.lostMods)) m.id = ++id;
        run.garage.lastModId = id;
        foreach (var job in run.repairs)
        {
            job.ownerId = 1;
            foreach (var p in job.pledges) p.playerId = 1;
        }
        return run;
    }

    static List<SavedSeat> TwoSeats() => new List<SavedSeat>
    {
        new SavedSeat { token = "secret-ann", name = "Ann", color = 2 }, new SavedSeat { token = "secret-bob/2", name = "Bob", color = 1 },
    };

    static byte[] FileOf(TeamRun run, List<SavedSeat> seats) => RunSave.Write(RunSave.Pack(run, seats), Then);

    static void EveryField()
    {
        Console.WriteLine("Saving: every field");
        var run = FilledRun();
        Check(Dump(RunCodec.Read(RunCodec.Write(run))) == Dump(run), "whatever a run and its garages have in them comes back");
        run = FilledGarageRun();
        var seats = TwoSeats();
        var result = RunSave.Read(FileOf(run, seats), out var saved);
        Check(result == RunSave.Result.Ok && Dump(saved.run) == Dump(run) && Dump(saved.seats) == Dump(seats) && saved.savedAt == Then, "and from a file too, with who had which seat");

        // SavedSeat has to have all of what matters in a seat.
        var seatType = typeof(PlayerRoster).GetNestedType("Seat", BindingFlags.NonPublic);
        Check(FieldsOf(seatType).Select(f => f.Name).OrderBy(n => n).SequenceEqual(typeof(SavedSeat).GetFields().Select(f => f.Name).OrderBy(n => n)), "a saved seat has all of a player's seat that isn't about their connection");
        var known = new[] { "RunState", "TeamRun", "CargoItem", "Seat" }.ToDictionary(n => n, n => n == "Seat" ? seatType : typeof(TeamRun).Assembly.GetTypes().First(t => t.Name == n));
        Check(notSaved.All(name => known[name.Split('.')[0]].GetField(name.Split('.')[1], AllFields) != null), "everything listed as not saved still exists");
        Check(!Encoding.UTF8.GetString(RunCodec.Write(run)).Contains("secret") && !saved.Describe().Contains("secret"), "tokens aren't in what clients are sent, or in the words about a save");
        Check(saved.Describe().StartsWith("Endless, before mountain ") && saved.Describe().Contains("Ann $") && saved.Describe().Contains("Bob $"), "which are: " + saved.Describe());
    }

    // NetworkRun lays these out again after going on with a save. The list is all it goes by.
    static void ModsLyingAtTheGarage()
    {
        Console.WriteLine("Saving: a mod knocked off at the garage");
        var run = new TeamRun(RunMode.Season, 5, new[] { 0, 1 });
        run.state.players[0].wallet.Add(5000);
        run.rules.SpawnLostMod(ModKind.Winch, 0.5f);
        int id = run.garage.lostMods[0].id;
        var result = RunSave.Read(FileOf(run, TwoSeats()), out var saved);
        int Count() => saved.run.garage.lostMods.Concat(saved.run.garages.Values.SelectMany(g => g.fitted.Concat(g.shed))).Count(m => m.id == id);
        Check(result == RunSave.Result.Ok && saved.run.garage.lostMods.Count == 1 && Count() == 1, "it is in the save, and nobody has it");
        Check(saved.run.TryScavengeMod(1, id) && Count() == 1 && saved.run.garage.lostMods.Count == 0 && !saved.run.TryScavengeMod(0, id), "once picked up there is still only one");
        RunSave.Read(FileOf(saved.run, TwoSeats()), out saved);
        Check(saved.run.garage.lostMods.Count == 0 && Count() == 1, "and the next save has nothing left to lay out");
    }

    static string SourceFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(path);

    static void OldFile()
    {
        Console.WriteLine("Saving: a file from before");
        byte[] now = FileOf(FilledGarageRun(), TwoSeats());
        string path = Path.Combine(SourceFolder(), $"season-v{RunSave.Version}.txt"), hint = "";
        bool same = false;
        try
        {
            byte[] file = Convert.FromBase64String(File.ReadAllText(path));
            same = RunSave.Read(file, out var saved) == RunSave.Result.Ok && FileOf(saved.run, saved.seats).SequenceEqual(file) && file.SequenceEqual(now);
        }
        catch (IOException) { }
        if (!same) hint = $". If the bytes have changed, raise RunSave.Version. If a field only has a new name, there is no need. Either way put this in Tools/tests/season-v(version).txt:\n{Convert.ToBase64String(now)}";
        Check(same, $"a save of version {RunSave.Version} still loads, byte for byte" + hint);
    }

    // ---------- Bad files ----------

    /// <summary>With the checksum put right again, as someone who knows how would.</summary>
    static byte[] Sealed(byte[] file)
    {
        byte[] body = file.Take(file.Length - 32).ToArray();
        return body.Concat(SHA256.HashData(body)).ToArray();
    }

    static byte[] WithVersion(byte[] file, int version)
    {
        byte[] other = (byte[])file.Clone();
        BitConverter.GetBytes(version).CopyTo(other, 8);
        return Sealed(other);
    }

    static void Refusals()
    {
        Console.WriteLine("Saving: files that are refused");
        byte[] good = FileOf(FilledGarageRun(), TwoSeats());
        RunSave.Result Read(byte[] file)
        {
            var result = RunSave.Read(file, out var saved);
            if ((result == RunSave.Result.Ok) != (saved != null)) Check(false, "half a run was loaded");
            return result;
        }
        Check(Enumerable.Range(0, good.Length).All(n => Read(good.Take(n).ToArray()) != RunSave.Result.Ok), "cut short anywhere");
        Check(Enumerable.Range(0, good.Length).All(n => { var bad = (byte[])good.Clone(); bad[n] ^= 1; return Read(bad) != RunSave.Result.Ok; }), "with any one byte changed");
        Check(Read(good.Append((byte)0).ToArray()) == RunSave.Result.Damaged, "with something added");
        Check(Read(null) == RunSave.Result.NotASave && Read(new byte[0]) == RunSave.Result.NotASave && Read(Encoding.UTF8.GetBytes("{\"money\":99999}")) == RunSave.Result.NotASave, "that aren't saves at all");
        Check(Read(WithVersion(good, RunSave.Version + 1)) == RunSave.Result.Newer && Read(WithVersion(good, RunSave.Version - 1)) == RunSave.Result.Older, "from newer and older versions, each called that");
        var words = ((RunSave.Result[])Enum.GetValues(typeof(RunSave.Result))).Where(r => r != RunSave.Result.Ok).Select(RunSave.Problem).ToList();
        Check(words.All(w => w.Length > 0) && words.Distinct().Count() == words.Count && RunSave.Problem(RunSave.Result.Ok) == "", "and each is told why");

        void Refused(string what, Action<TeamRun, List<SavedSeat>> change)
        {
            var (run, seats) = (FilledGarageRun(), TwoSeats());
            change(run, seats);
            Check(Read(FileOf(run, seats)) == RunSave.Result.Damaged, "an intact file with " + what);
        }
        Refused("a run that isn't at the garage", (r, s) => r.state.phase = RunPhase.Driving);
        Refused("a run that is over", (r, s) => r.state.phase = RunPhase.Won);
        Refused("a mountain of the day", (r, s) => r.state.mode = RunMode.Daily);
        Refused("a mode there isn't", (r, s) => r.state.mode = (RunMode)77);
        Refused("a mod there isn't", (r, s) => r.garages[0].shed[0].kind = (ModKind)200);
        Refused("one mod in two places", (r, s) => r.garages[0].shed[0].id = r.garages[1].fitted[0].id);
        Refused("cargo there isn't", (r, s) => r.state.board[0].typeId = "gold");
        Refused("a player with no seat", (r, s) => s.RemoveAt(1));
        Refused("a player nobody can come back as", (r, s) => s[1].token = "");
        Refused("two players with one token", (r, s) => s[1].token = s[0].token);
        Refused("a name that isn't clean", (r, s) => s[1].name = "<size=99>Bob");
        Refused("a loaner only half given", (r, s) => r.garages[0].hasLoaner = false);
        Refused("a repair for nobody", (r, s) => r.repairs[0].ownerId = 50);

        var random = new Random(5);
        for (int i = 0; i < 100000; i++)
        {
            byte[] bad = (byte[])good.Clone();
            for (int n = random.Next(1, 5); n > 0; n--) bad[random.Next(12, bad.Length - 32)] = (byte)(random.Next(3) == 0 ? 255 : random.Next(256));
            if (random.Next(4) == 0) bad = bad.Take(random.Next(12, bad.Length)).Concat(new byte[32]).ToArray();
            Read(Sealed(bad));
        }
        Check(true, "100,000 damaged ones with the checksum put right throw nothing");
    }

    /// <summary>Whatever a crew does, their run can be saved each time they are at the garage.</summary>
    static void RandomRuns()
    {
        Console.WriteLine("Saving: random runs");
        var random = new Random(11);
        int saves = 0, bad = 0, longest = 0;
        for (int game = 0; game < 60; game++)
        {
            var roster = new PlayerRoster();
            for (ulong c = 0; c < 6; c++) roster.Sit(c, "token" + c, "", "P" + c);
            var run = new TeamRun(RunMode.Endless, (ulong)game, Enumerable.Range(0, 4));
            foreach (var p in run.state.players) p.wallet.Add(3000);
            for (int i = 0; i < 400 && !run.state.IsOver; i++)
            {
                int id = random.Next(6), other = random.Next(6);
                bool known = run.garages.ContainsKey(id);
                switch (random.Next(11))
                {
                    case 0: run.TryStartMountain(DriveTimes); break;
                    case 1: run.TryLeaveCamp(); break;
                    case 2: case 3: run.TryArrive(id, random.Next(3) == 0); break;
                    case 4: if (random.Next(3) == 0) run.TryTotalCar(id); break;
                    case 5: run.TryDisconnect(id); break;
                    case 6: run.TryConnect(id); break;
                    case 7:
                        if (run.state.phase == RunPhase.QuotaCheck) run.state.ledger.chippedIn = run.state.ledger.quota;
                        run.TrySettle();
                        break;
                    case 8:
                        if (!known) break;
                        run.DamageInWorld(id).axleBend = -0.6f;
                        if (run.garages[id].fitted.Count > 0) run.rules.LoseMod(run.garages[id], run.garages[id].fitted[0].id);
                        if (run.garage.lostMods.Count > 0) run.TryScavengeMod(id, run.garage.lostMods[0].id);
                        break;
                    default:
                        int mod = known && run.garages[id].shed.Count > 0 ? run.garages[id].shed[0].id : random.Next(11);
                        run.Handle(id, new RunRequest { kind = (RunRequestKind)random.Next(12), a = random.Next(3) == 0 ? 0 : mod, target = other });
                        break;
                }
                if (!RunSave.CanSave(run)) continue;
                saves++;
                byte[] file = FileOf(run, roster.Save(run.garages.ContainsKey));
                longest = Math.Max(longest, file.Length);
                if (RunSave.Read(file, out var saved) != RunSave.Result.Ok || Dump(saved.run) != Dump(run)) bad++;
            }
        }
        Check(saves > 1000 && bad == 0, $"{saves} saves of runs at the garage all load again, {bad} didn't");
        Check(longest < RunSave.MostBytes / 100, $"the largest was {longest} bytes");
    }

    // ---------- On disk ----------

    static void Files()
    {
        Console.WriteLine("Saving: files on disk");
        string folder = Path.Combine(Path.GetTempPath(), "downhill-save-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var file = new RunSaveFile(Path.Combine(folder, "new", "season.save"));
            var found = file.Look();
            Check(!found.Any && !Directory.Exists(folder), "with nothing saved there is nothing to go on with, and looking makes nothing");
            Check(file.Delete() == null, "and nothing to delete");

            byte[] With(int money)
            {
                var run = new TeamRun(RunMode.Season, 5, new[] { 0 });
                run.state.players[0].wallet = new Wallet(money);
                return FileOf(run, new List<SavedSeat> { new SavedSeat { token = "secret", name = "Ann", color = 0 } });
            }
            int Money(RunSaveFile.Found f) => f.saved == null ? -1 : f.saved.run.state.players[0].wallet.balance;
            bool Is(string path, byte[] bytes) => File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(bytes);

            Check(file.Write(With(1)) == null && Money(file.Look()) == 1 && !File.Exists(file.BackupPath), "the first save");
            Check(file.Write(With(2)) == null && Money(file.Look()) == 2 && Is(file.BackupPath, With(1)), "the next one, with the one before it as a backup");
            Check(file.Write(With(3)) == null && Is(file.BackupPath, With(2)) && Directory.GetFiles(Path.GetDirectoryName(file.Path)).Length == 2, "only ever one backup, and nothing left lying about");
            Check(Money(file.Look()) == 3 && Money(file.Look()) == 3 && Is(file.Path, With(3)), "loading it leaves it there");
            if (!OperatingSystem.IsWindows())
                Check(new[] { file.Path, file.BackupPath }.All(p => File.GetUnixFileMode(p) == (UnixFileMode.UserRead | UnixFileMode.UserWrite)), "nobody else on the computer can read them");
            Check(file.Write(With(4).Take(50).ToArray()) != null && Money(file.Look()) == 3, "something that wouldn't load is never written");

            byte[] broken = With(3).Take(60).ToArray();
            File.WriteAllBytes(file.Path, broken);
            found = file.Look();
            Check(Money(found) == 2 && found.problem.Contains("damaged") && found.problem.Contains("copy") && Is(file.Path, broken), "a damaged one gives the backup, says so, and stays as it is");
            Check(!found.problem.Contains("secret") && !found.problem.Contains(folder), "without saying anything private");
            Check(file.Write(With(5)) == null && Money(file.Look()) == 5 && Is(file.AsidePath, broken) && Is(file.BackupPath, With(2)), "saving then moves it aside, and doesn't lose the good backup to it");

            byte[] newer = WithVersion(With(9), RunSave.Version + 1);
            File.WriteAllBytes(file.Path, newer);
            File.Delete(file.BackupPath);
            found = file.Look();
            Check(found.saved == null && found.Any && found.problem.Contains("newer") && Is(file.Path, newer), "one from a newer version with no backup can't be played, but still counts as something to lose");
            Check(file.Write(With(6)) == null && Is(file.AsidePath, newer) && Money(file.Look()) == 6, "and is kept when a new run is saved");

            file.Write(With(7));
            File.Delete(file.Path);
            Check(Money(file.Look()) == 6 && file.Look().problem == "", "if the game stopped between moving the old one and the new one, the old one is there");
            Check(file.Write(With(8)) == null && Money(file.Look()) == 8, "and saving goes on");
            File.WriteAllBytes(file.Path + ".tmp", broken);
            Check(Money(file.Look()) == 8 && file.Write(With(9)) == null && Money(file.Look()) == 9, "half a file that was being written is ignored");

            Check(file.Delete() == null && !file.Look().Any && !File.Exists(file.BackupPath), "a run that is over leaves nothing to go on with, not even its backup");
            Directory.CreateDirectory(file.Path);
            Check(file.Look().problem.Contains("opened") && file.Write(With(1)) != null && Directory.Exists(file.Path), "a folder in its place is left alone, and said to be a problem");
            File.WriteAllText(Path.Combine(folder, "blocked"), "");
            var blocked = new RunSaveFile(Path.Combine(folder, "blocked", "season.save"));
            Check(blocked.Write(With(1)) != null && !blocked.Look().Any, "where nothing can be written it says so, and doesn't throw");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    // ---------- Coming back ----------

    static void Seats()
    {
        Console.WriteLine("Saving: who is who");
        var before = new PlayerRoster();
        before.Sit(0, "ann", "a", "Ann");
        before.Sit(1, "bob", "b", "Bob");
        before.Sit(2, "gone", "g", "Gone");
        before.Sit(3, "cat", "c", "Cat");
        before.Sit(4, "bob", "b2", "Bob"); // a second copy on Bob's machine
        var saved = before.Save(id => id != 2);
        Check(saved.Count == 5 && saved[2].token == "" && saved[2].name == "" && saved[4].token == "bob#2", "seats are saved, but nothing about someone who wasn't in the run");

        var now = new PlayerRoster();
        now.Sit(0, "ann", "a9", "Ann");
        now.Sit(1, "new", "n", "Cat"); // someone else with a name from the save, and a colour that was Bob's
        now.Sit(2, "cat", "c9", "Cat");
        now.Sit(3, "pest", "p", "Pest");
        now.Ban(3);
        now.Leave(3);
        now.Restore(saved);
        Check(now.PlayerOf(0) == 0 && now.PlayerOf(2) == 3 && now.PlayerOf(1) == 5, "players in it get their ids back, and anyone new comes after them");
        Check(now.ColorOf(0) == before.ColorOf(0) && now.ColorOf(2) == before.ColorOf(3), "and their colours");
        Check(new ulong[] { 0, 1, 2 }.Select(c => now.ColorOf(c)).Distinct().Count() == 3, "which nobody else here has");
        var names = now.Names.ToList();
        Check(names[0] == "Ann" && names[1] == "Bob" && names[2] == "Player 3" && names[3] == "Cat" && names[5] == "Cat (2)", "and their names: " + string.Join(", ", names));
        Check(now.Banned("pest") && !now.Banned("cat") && !now.Banned("ann") && !now.Banned("bob") && !now.Banned("new"), "someone the host removed stays out, and nobody else does");
        Check(now.DeadConnection("cat", "c9") == 2, "their connections are still theirs");
        now.Leave(0);
        Check(now.IdFor("bob") == 1 && now.Sit(9, "bob", "b9", "Bob") == 1 && now.Names.ElementAt(1) == "Bob", "someone who comes later gets their seat then");
        Check(now.Sit(10, "bob", "b10", "Bob") == 4, "and so does the second copy on their machine");
        Check(now.IdFor("") == PlayerRoster.Nobody && now.Sit(11, "gone", "g9", "Gone") == 7, "the empty seat is nobody's");

        var banned = new PlayerRoster();
        banned.Sit(0, "ann"); banned.Sit(1, "bob"); banned.Ban(1); banned.Leave(1);
        banned.Restore(saved);
        Check(banned.Banned("bob") && !banned.Banned("cat"), "someone removed today can't come back through the save either");

        // Everyone here at once, in any order, over and over.
        var random = new Random(2);
        bool fine = true;
        for (int i = 0; i < 2000; i++)
        {
            var roster = new PlayerRoster();
            var tokens = new[] { "ann", "bob", "cat", "bob#2", "x", "y" }.OrderBy(_ => random.Next()).Take(4).ToArray();
            for (int c = 0; c < 4; c++) roster.Sit((ulong)c, tokens[c], "l" + c, random.Next(2) == 0 ? "Bob" : null);
            roster.Restore(saved);
            for (int c = 0; c < 4; c++)
            {
                int id = roster.PlayerOf((ulong)c), was = saved.FindIndex(s => s.token == tokens[c]);
                fine &= was >= 0 ? id == was : id >= saved.Count;
            }
            fine &= Enumerable.Range(0, 4).Select(c => roster.ColorOf((ulong)c)).Distinct().Count() == 4 && roster.Names.Distinct().Count() == roster.Names.Count();
        }
        Check(fine, "whoever is here, everyone has their own id, colour and name");
    }

    static void ComingBack()
    {
        Console.WriteLine("Saving: going on without everyone");
        // Four play a mountain. Bob has a car worth keeping.
        var roster = new PlayerRoster();
        for (ulong c = 0; c < 4; c++) roster.Sit(c, "token" + c, "", new[] { "Ann", "Bob", "Cat", "Dan" }[c]);
        var run = new TeamRun(RunMode.Season, 77, Enumerable.Range(0, 4));
        foreach (var p in run.state.players) p.wallet = new Wallet(1000);
        run.Handle(1, new RunRequest { kind = RunRequestKind.Buy, a = (int)ModKind.Winch });
        run.Handle(1, new RunRequest { kind = RunRequestKind.Fit, a = 1 });
        run.Handle(1, new RunRequest { kind = RunRequestKind.Buy, a = (int)ModKind.RollCage });
        run.garages[1].damage.brakeFade = 0.5f;
        run.garages[1].spares[1] = 2;
        DriveDown(run);
        run.Handle(1, new RunRequest { kind = RunRequestKind.PledgeRepair, a = 10, target = 1 });
        Check(run.state.phase == RunPhase.Garage && run.state.mountain == 1 && run.repairs.Count == 1, "(at the garage after a mountain, with money promised)");
        string bobs = Dump(run.garages[1]);
        int money = run.state.FindPlayer(1).wallet.balance;

        RunSave.Read(FileOf(run, roster.Save(run.garages.ContainsKey)), out var saved);
        run = saved.run;
        foreach (var p in run.state.players.ToList()) run.TryDisconnect(p.id); // as NetworkRun does
        run.TryConnect(0);
        run.TryConnect(2);
        Check(run.TryConnect(4) && run.TryConnect(5) && !run.TryConnect(6), "with two of four back, two new players can join, and no more");
        Check(!run.TryConnect(1), "a returning player waits like anyone while four are connected");
        run.TryDisconnect(5);
        Check(run.repairs.Count == 0 && run.state.FindPlayer(1).wallet.balance == money, "someone who isn't back pays nothing they had promised");
        DriveDown(run);
        Check(run.state.phase == RunPhase.Garage && run.state.mountain == 2, "nobody waits for those who aren't back");
        Check(run.lastSettlement.fullCrew && run.lastSettlement.pay.All(p => p.playerId != 1 && p.playerId != 3), "the crew still gets the full crew bonus without them, and shares its pay between those who were there");
        Check(Dump(run.garages[1]) == bobs && run.state.FindPlayer(1).wallet.balance == money, "a mountain later they have lost nothing");
        Check(run.TryConnect(1) && run.BuildInWorld(1).Has(ModKind.Winch) && run.DamageInWorld(1).brakeFade == 0.5f && run.garages[1].spares[1] == 2
              && run.PlaceOf(1) == GaragePlace.Base, "and find their money, car, damage, mods and spares when they come");

        var season = new TeamRun(RunMode.Season, 1, new[] { 0 });
        Check(RunSave.CanSave(season) && !RunSave.CanSave(new TeamRun(RunMode.Daily, 1, new[] { 0 })) && !RunSave.CanSave(null), "a Season is saved from the start, and a mountain of the day never is");
        season.TryStartMountain(DriveTimes);
        Check(!RunSave.CanSave(season), "nothing is saved on a mountain");
        while (!season.state.IsOver) { DriveDown(season); season.TryStartMountain(DriveTimes); }
        Check(season.state.phase == RunPhase.Won && !RunSave.CanSave(season), "or once it is won");
    }

    /// <summary>To the garage or the end after a mountain, with the quota met.</summary>
    static void DriveDown(TeamRun run)
    {
        run.TryStartMountain(DriveTimes);
        while (run.state.phase == RunPhase.Driving || run.state.phase == RunPhase.AtCamp)
        {
            run.TryLeaveCamp();
            foreach (var p in run.state.players.ToList()) run.TryArrive(p.id);
        }
        run.state.ledger.chippedIn = run.state.ledger.quota;
        run.TrySettle();
    }

    static void Voices()
    {
        Console.WriteLine("Saving: who is muted");
        var mix = new VoiceMix();
        mix.SetMuted(1, true);
        mix.SetMuted(3, true);
        mix.Turn(2, 2);
        mix.Renumber(new Dictionary<int, int> { [0] = 0, [1] = 2, [2] = 1 });
        Check(mix.IsMuted(2) && !mix.IsMuted(1) && mix.Volume(1) == 1.5f && mix.Volume(2) == 1f, "mutes and volumes follow players to their new ids");
        Check(!mix.IsMuted(3), "and aren't passed on to a stranger");
    }
}
