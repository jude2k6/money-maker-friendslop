using System;
using System.Collections.Generic;
using System.IO;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;

namespace Downhill.Rules.Run
{
    /// <summary>
    /// Packs a run into bytes for the host to send, and back into a copy that clients can ask anything the host
    /// can. Leaves out the configs, which every copy of the game has, and stageSeconds and how long cargo has been
    /// escorted, which would make the bytes differ all the time and are sent by themselves.
    /// A new field in any of these classes must be added here.
    /// </summary>
    public static class RunCodec
    {
        public static byte[] Write(TeamRun run)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            var s = run.state;
            w.Write((byte)s.mode);
            w.Write(s.seed);
            w.Write(s.date);
            w.Write((byte)s.phase);
            w.Write((byte)s.firedReason);
            w.Write(s.mountain);
            w.Write(s.stop);
            WriteList(w, s.driveSeconds, w.Write);
            WriteList(w, s.players, p =>
            {
                w.Write(p.id);
                w.Write(p.connected);
                w.Write(p.arrived);
                w.Write((byte)p.ride);
                w.Write(p.newcomer);
                w.Write(p.wallet.balance);
                WriteGarage(w, run.garages[p.id]);
                WriteTally(w, run.tallies[p.id]);
            });
            WriteList(w, s.cargo, c => WriteCargo(w, c));
            WriteList(w, s.board, c => WriteCargo(w, c));
            w.Write(s.nextCargoId);

            w.Write(s.ledger.quota);
            WriteList(w, s.ledger.deliveries, d => { w.Write(d.cargoId); w.Write(d.playerId); w.Write(d.amount); w.Write(d.escort); });
            w.Write(s.ledger.timeBonus);
            w.Write(s.ledger.fullCrew);
            w.Write(s.ledger.chippedIn);

            w.Write(run.garage.lastModId);
            w.Write(run.garage.cursedModAppeared);
            WriteList(w, run.garage.lostMods, m => WriteMod(w, m));
            w.Write(run.loanersIssued);
            WriteList(w, run.repairs, j =>
            {
                w.Write(j.ownerId);
                w.Write(j.parts);
                WriteList(w, j.pledges, p => { w.Write(p.playerId); w.Write(p.amount); });
            });

            w.Write(run.lastSettlement != null);
            if (run.lastSettlement != null) WriteSettlement(w, run.lastSettlement);
            w.Flush();
            return stream.ToArray();
        }

        /// <summary>stageSeconds is 0 in the copy until the caller sets it.</summary>
        public static TeamRun Read(byte[] bytes, EconomyConfig economy = null, GarageConfig prices = null)
        {
            using var r = new BinaryReader(new MemoryStream(bytes));
            var s = new RunState { config = economy ?? new EconomyConfig() };
            var run = new TeamRun(s, new RunGarage(), prices);
            s.mode = (RunMode)r.ReadByte();
            s.seed = r.ReadUInt64();
            s.date = r.ReadInt32();
            s.phase = (RunPhase)r.ReadByte();
            s.firedReason = (FiredReason)r.ReadByte();
            s.mountain = r.ReadInt32();
            s.stop = r.ReadInt32();
            s.driveSeconds = ReadList(r, r.ReadSingle).ToArray();
            s.players = ReadList(r, () =>
            {
                var p = new RunPlayer
                {
                    id = r.ReadInt32(), connected = r.ReadBoolean(), arrived = r.ReadBoolean(),
                    ride = (Ride)r.ReadByte(), newcomer = r.ReadBoolean(), wallet = new Wallet(r.ReadInt32()),
                };
                run.garages.Add(p.id, ReadGarage(r));
                run.tallies.Add(p.id, ReadTally(r));
                return p;
            });
            s.cargo = ReadList(r, () => ReadCargo(r));
            s.board = ReadList(r, () => ReadCargo(r));
            s.nextCargoId = r.ReadInt32();

            s.ledger.quota = r.ReadInt32();
            s.ledger.deliveries = ReadList(r, () => new Delivery { cargoId = r.ReadInt32(), playerId = r.ReadInt32(), amount = r.ReadInt32(), escort = r.ReadInt32() });
            s.ledger.timeBonus = r.ReadInt32();
            s.ledger.fullCrew = r.ReadBoolean();
            s.ledger.chippedIn = r.ReadInt32();

            run.garage.lastModId = r.ReadInt32();
            run.garage.cursedModAppeared = r.ReadBoolean();
            run.garage.lostMods = ReadList(r, () => ReadMod(r));
            run.loanersIssued = r.ReadInt32();
            run.repairs.AddRange(ReadList(r, () => new RepairJob
            {
                ownerId = r.ReadInt32(), parts = r.ReadInt32(),
                pledges = ReadList(r, () => new RepairPledge { playerId = r.ReadInt32(), amount = r.ReadInt32() }),
            }));
            if (r.ReadBoolean()) run.lastSettlement = ReadSettlement(r);
            return run;
        }

        static void WriteTally(BinaryWriter w, PlayerTally t)
        {
            w.Write(t.delivered);
            w.Write(t.helped);
            w.Write(t.wrecks);
            w.Write(t.firstIn);
            w.Write(t.walkedIn);
        }

        static PlayerTally ReadTally(BinaryReader r) => new PlayerTally
        {
            delivered = r.ReadInt32(), helped = r.ReadInt32(), wrecks = r.ReadInt32(), firstIn = r.ReadInt32(), walkedIn = r.ReadInt32(),
        };

        static void WriteGarage(BinaryWriter w, PlayerGarage g)
        {
            w.Write((byte)g.wheelbase);
            WriteList(w, g.fitted, m => WriteMod(w, m));
            WriteList(w, g.shed, m => WriteMod(w, m));
            WriteDamage(w, g.damage);
            foreach (int spares in g.spares) w.Write((byte)spares);
            w.Write(g.hasLoaner);
            w.Write((byte)g.loanerBody);
            WriteDamage(w, g.loanerDamage);
        }

        static PlayerGarage ReadGarage(BinaryReader r) => new PlayerGarage
        {
            wheelbase = (Wheelbase)r.ReadByte(),
            fitted = ReadList(r, () => ReadMod(r)),
            shed = ReadList(r, () => ReadMod(r)),
            damage = ReadDamage(r),
            spares = new int[] { r.ReadByte(), r.ReadByte() },
            hasLoaner = r.ReadBoolean(),
            loanerBody = (LoanerBody)r.ReadByte(),
            loanerDamage = ReadDamage(r),
        };

        static void WriteMod(BinaryWriter w, ModInstance m)
        {
            w.Write(m.id);
            w.Write((byte)m.kind);
            w.Write(m.condition);
            w.Write(m.scavenged);
        }

        static ModInstance ReadMod(BinaryReader r) => new ModInstance
        {
            id = r.ReadInt32(), kind = (ModKind)r.ReadByte(), condition = r.ReadSingle(), scavenged = r.ReadBoolean(),
        };

        static void WriteDamage(BinaryWriter w, CarDamageSummary d)
        {
            w.Write(d.axleBend);
            w.Write(d.steeringJam);
            w.Write(d.brakeFade);
            for (int i = 0; i < CarDamageSummary.WheelCount; i++) { w.Write(d.wheelLoose[i]); w.Write(d.wheelDetached[i]); }
            w.Write(d.windshieldSmashed);
            w.Write(d.doorLoose);
            w.Write(d.loosePanels);
            w.Write(d.tornPanels);
            w.Write(d.totalled);
        }

        static CarDamageSummary ReadDamage(BinaryReader r)
        {
            var d = new CarDamageSummary { axleBend = r.ReadSingle(), steeringJam = r.ReadSingle(), brakeFade = r.ReadSingle() };
            for (int i = 0; i < CarDamageSummary.WheelCount; i++) { d.wheelLoose[i] = r.ReadSingle(); d.wheelDetached[i] = r.ReadBoolean(); }
            d.windshieldSmashed = r.ReadSingle();
            d.doorLoose = r.ReadSingle();
            d.loosePanels = r.ReadByte();
            d.tornPanels = r.ReadByte();
            d.totalled = r.ReadBoolean();
            return d;
        }

        static void WriteCargo(BinaryWriter w, CargoItem c)
        {
            w.Write(c.id);
            w.Write(c.typeId);
            w.Write(c.value);
            w.Write(c.condition);
            w.Write(c.destinationStop);
            w.Write(c.carrierId);
            w.Write(c.partnerId);
            w.Write(c.uncrated);
            w.Write(c.onTheRun);
            w.Write((byte)c.payPercent);
        }

        static CargoItem ReadCargo(BinaryReader r) => new CargoItem
        {
            id = r.ReadInt32(), typeId = r.ReadString(), value = r.ReadInt32(), condition = r.ReadSingle(),
            destinationStop = r.ReadInt32(), carrierId = r.ReadInt32(), partnerId = r.ReadInt32(),
            uncrated = r.ReadBoolean(), onTheRun = r.ReadBoolean(), payPercent = r.ReadByte(),
        };

        static void WriteSettlement(BinaryWriter w, Settlement s)
        {
            w.Write(s.cargoTotal);
            w.Write(s.timeBonus);
            w.Write(s.fullCrew);
            w.Write(s.chippedIn);
            w.Write(s.teamTotal);
            w.Write(s.quota);
            w.Write(s.quotaMet);
            w.Write(s.surplus);
            WriteList(w, s.pay, p => { w.Write(p.playerId); w.Write(p.delivered); w.Write(p.paid); });
            w.Write(s.escortPay);
        }

        static Settlement ReadSettlement(BinaryReader r) => new Settlement
        {
            cargoTotal = r.ReadInt32(), timeBonus = r.ReadInt32(), fullCrew = r.ReadBoolean(), chippedIn = r.ReadInt32(),
            teamTotal = r.ReadInt32(), quota = r.ReadInt32(), quotaMet = r.ReadBoolean(), surplus = r.ReadInt32(),
            pay = ReadList(r, () => new PlayerPay { playerId = r.ReadInt32(), delivered = r.ReadInt32(), paid = r.ReadInt32() }),
            escortPay = r.ReadInt32(),
        };

        static void WriteList<T>(BinaryWriter w, IReadOnlyCollection<T> items, Action<T> write)
        {
            w.Write(items.Count);
            foreach (var item in items) write(item);
        }

        static List<T> ReadList<T>(BinaryReader r, Func<T> read)
        {
            var items = new List<T>();
            for (int n = r.ReadInt32(); n > 0; n--) items.Add(read());
            return items;
        }
    }
}
