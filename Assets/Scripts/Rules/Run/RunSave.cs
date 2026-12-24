using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;

namespace Downhill.Rules.Run
{
    /// <summary>Who had one of the seats in a saved run. See PlayerRoster.</summary>
    public sealed class SavedSeat
    {
        /// <summary>Anyone who knew it could take this player's place, so never log, show or send it. Empty for a seat that isn't in the run.</summary>
        public string token = "";
        public string name = "";
        public int color = PlayerRoster.Nobody;
    }

    /// <summary>A run as it was at the garage, and who its players were.</summary>
    public sealed class SavedRun
    {
        /// <summary>In UTC, to the second.</summary>
        public DateTime savedAt;
        public TeamRun run;
        /// <summary>In order of player id.</summary>
        public List<SavedSeat> seats = new List<SavedSeat>();

        /// <summary>Such as "Season, before mountain 3 of 5, saved on 2026-12-24 at 18:30. Crew: Ann $120, Bob $40."</summary>
        public string Describe()
        {
            var s = run.state;
            string of = s.mode == RunMode.Season ? $" of {s.config.seasonMountains}" : "";
            string when = savedAt.ToLocalTime().ToString("yyyy-MM-dd 'at' HH:mm", CultureInfo.InvariantCulture);
            return $"{s.mode}, before mountain {s.mountain + 1}{of}, saved on {when}. Crew: {string.Join(", ", s.players.Select(p => $"{seats[p.id].name} ${p.wallet.balance}"))}.";
        }
    }

    /// <summary>
    /// The format of a saved run: a mark, a version, what RunCodec packs, the seats, and a checksum over all of it. A
    /// file is taken whole or not at all, so anything cut off, damaged or edited is refused, and nothing here throws.
    /// It is only ever a run at the garage, where nobody is halfway through anything.
    /// </summary>
    public static class RunSave
    {
        public enum Result { Ok, NotASave, Damaged, Newer, Older }

        /// <summary>
        /// Raise it whenever the bytes change, here or in RunCodec. Older saves are then refused, unless Read learns to
        /// read them. A test keeps a file of this version and fails if it no longer loads.
        /// </summary>
        public const int Version = 1;
        /// <summary>Far more than any run needs. Nothing larger is even read.</summary>
        public const int MostBytes = 1 << 20;
        const int HashBytes = 32, HeadBytes = 12;

        // The mark, the version after it and the checksum at the end stay as they are in every version.
        static readonly byte[] mark = Encoding.ASCII.GetBytes("DHSEASON");

        /// <summary>The mountain of the day is over in one go, and it is another one tomorrow.</summary>
        public static bool Keeps(RunMode mode) => mode == RunMode.Season || mode == RunMode.Endless;

        /// <summary>Whether this is a moment to save.</summary>
        public static bool CanSave(TeamRun run) => run != null && Keeps(run.state.mode) && run.state.phase == RunPhase.Garage;

        /// <summary>Everything but the time, so that two of these can be compared to see whether there is anything new.</summary>
        public static byte[] Pack(TeamRun run, IReadOnlyCollection<SavedSeat> seats)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            byte[] packed = RunCodec.Write(run);
            w.Write(packed.Length);
            w.Write(packed);
            w.Write(seats.Count);
            foreach (var seat in seats)
            {
                w.Write(seat.token);
                w.Write(seat.name);
                w.Write(seat.color);
            }
            w.Flush();
            return stream.ToArray();
        }

        /// <param name="packed">From Pack.</param>
        public static byte[] Write(byte[] packed, DateTime utc)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(mark);
            w.Write(Version);
            w.Write(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeSeconds());
            w.Write(packed);
            w.Flush();
            w.Write(Hash(stream.ToArray()));
            w.Flush();
            return stream.ToArray();
        }

        /// <param name="saved">Null unless the answer is Ok.</param>
        public static Result Read(byte[] file, out SavedRun saved, EconomyConfig economy = null, GarageConfig prices = null)
        {
            saved = null;
            if (file == null || file.Length < mark.Length || !file.Take(mark.Length).SequenceEqual(mark)) return Result.NotASave;
            if (file.Length < HeadBytes + HashBytes || file.Length > MostBytes) return Result.Damaged;
            byte[] body = file.Take(file.Length - HashBytes).ToArray();
            if (!Hash(body).SequenceEqual(file.Skip(body.Length))) return Result.Damaged;
            int version = BitConverter.ToInt32(file, mark.Length);
            if (version != Version) return version > Version ? Result.Newer : Result.Older;

            // The checksum rules out accidents. This is for a file that somebody has made.
            try
            {
                using var stream = new MemoryStream(body, HeadBytes, body.Length - HeadBytes);
                using var r = new BinaryReader(stream);
                var read = new SavedRun { savedAt = DateTimeOffset.FromUnixTimeSeconds(r.ReadInt64()).UtcDateTime };
                int length = r.ReadInt32();
                if (length < 0 || length > stream.Length - stream.Position) return Result.Damaged;
                byte[] packed = r.ReadBytes(length);
                read.run = RunCodec.Read(packed, economy, prices);
                for (int n = r.ReadInt32(); n > 0; n--) read.seats.Add(new SavedSeat { token = r.ReadString(), name = r.ReadString(), color = r.ReadInt32() });
                // If either half had more in it than was read, it isn't what it says it is.
                if (stream.Position != stream.Length || !RunCodec.Write(read.run).SequenceEqual(packed) || !MakesSense(read, prices ?? new GarageConfig())) return Result.Damaged;
                saved = read;
                return Result.Ok;
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is FormatException || e is OverflowException || e is IndexOutOfRangeException || e is InvalidOperationException)
            {
                return Result.Damaged;
            }
        }

        /// <summary>Ends a sentence that starts "The saved run ".</summary>
        public static string Problem(Result result)
        {
            switch (result)
            {
                case Result.Ok: return "";
                case Result.Newer: return "is from a newer version of the game.";
                case Result.Older: return "is from an older version of the game, which this one can't read.";
                case Result.NotASave: return "isn't a file this game made.";
                default: return "is damaged or has been changed.";
            }
        }

        /// <summary>Whether the rest of the game could play this without tripping over it.</summary>
        static bool MakesSense(SavedRun saved, GarageConfig prices)
        {
            var (run, seats) = (saved.run, saved.seats);
            var s = run.state;
            if (!CanSave(run) || s.firedReason != FiredReason.None || s.mountain < 0 || s.mountain > 100000 || s.players.Count == 0) return false;
            if (s.players.Any(p => p.id < 0 || p.id >= seats.Count || seats[p.id].token.Trim().Length == 0)) return false;
            // Names are sent to everyone, and tokens decide who gets what.
            if (seats.Any(seat => PlayerNames.Clean(seat.name) != seat.name || seat.color < PlayerRoster.Nobody || seat.color >= PlayerRoster.Colors)) return false;
            if (!Distinct(seats.Select(seat => seat.token).Where(token => token.Length > 0))) return false;
            if (s.cargo.Concat(s.board).Any(c => CargoCatalogue.All.All(type => type.id != c.typeId))) return false;
            if (run.repairs.Any(job => !run.garages.ContainsKey(job.ownerId) || job.pledges.Any(p => !run.garages.ContainsKey(p.playerId)))) return false;

            foreach (var p in s.players)
            {
                var g = run.garages[p.id];
                if (!p.arrived || p.ride != (g.hasLoaner ? Ride.Loaner : Ride.OwnCar)) return false;
                if (!Enum.IsDefined(typeof(Wheelbase), g.wheelbase) || !Enum.IsDefined(typeof(LoanerBody), g.loanerBody)) return false;
            }
            // A mod in two places would be two mods.
            var mods = run.garages.Values.SelectMany(g => g.fitted.Concat(g.shed)).Concat(run.garage.lostMods).ToList();
            return mods.All(m => prices.Find(m.kind) != null && m.id > 0 && m.id <= run.garage.lastModId) && Distinct(mods.Select(m => m.id));
        }

        static bool Distinct<T>(IEnumerable<T> items)
        {
            var seen = new HashSet<T>();
            return items.All(seen.Add);
        }

        static byte[] Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return sha.ComputeHash(bytes);
        }
    }
}
