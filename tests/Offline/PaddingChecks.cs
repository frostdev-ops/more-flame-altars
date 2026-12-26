// SPDX-License-Identifier: MIT
// Offline checks for Enshrouded's 4-byte zero transport padding on every channel decoder in Messages.cs and
// PreviewMessages.cs (0.5.13): single-frame messages arrive padded with 0 to 3 zero bytes to a multiple of 4.
using System.Numerics;
using Kiln;
using MoreFlameAltars;

internal static class PaddingChecks
{
    public static int Run()
    {
        var n = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("padding: " + name);
            n++;
        }
        void Reject(Action decode, string name)
        {
            try { decode(); }
            catch (NetFormatException) { n++; return; }
            throw new Exception("padding: " + name);
        }
        byte[] Bytes<T>(T m) where T : INetMessage<T>
        {
            var w = new NetWriter();
            m.Encode(w);
            return w.WrittenSpan.ToArray();
        }
        static byte[] PadZeros(byte[] raw, int zeros) => [.. raw, .. new byte[zeros]];
        static byte[] PadFrame(byte[] raw)
        {
            var padded = (raw.Length + 3) & ~3;
            return PadZeros(raw, padded - raw.Length);
        }
        static byte[] PadGarbage(byte[] raw, int count) => [.. raw, .. Enumerable.Repeat((byte)0x01, count)];
        T Decode<T>(byte[] bytes) where T : INetMessage<T>
        {
            var r = new NetReader(bytes);
            return T.Decode(ref r);
        }

        // ---- AltarsState: pre-0.5.2 (no reach, no merged), 0.5.2 (reach, no merged), 0.5.3 (reach + merged)
        AltarsState State(float reach, int merged) => new(false, true, false, true, "", 1, 20, 33, 128, 0, 1,
            [16, 0, 0, 0, 1, 1, 100, 32], [16, 0, 0, 0, 1, 1, 100, 32], [16, 16], [1, 1], [40, 80, 120, 160, 160], reach, merged);

        var stateOld = Bytes(State(-1, -1));
        var state052 = Bytes(State(32, -1));
        var state053 = Bytes(State(32, 33));
        foreach (var pad in new[] { 0, 1, 2, 3 })
        {
            var dOld = Decode<AltarsState>(PadZeros(stateOld, pad));
            Check(dOld.Reach == -1 && dOld.MergedZones == -1 && dOld.Running[SettingIndex.PlaceReach] == 8,
                $"AltarsState pre-0.5.2 with {pad} zero pad byte(s)");
            var d052 = Decode<AltarsState>(PadZeros(state052, pad));
            Check(d052.Reach == 32 && d052.MergedZones == -1 && d052.Running[SettingIndex.PlaceReach] == 32,
                $"AltarsState 0.5.2 with {pad} zero pad byte(s)");
            var d053 = Decode<AltarsState>(PadZeros(state053, pad));
            Check(d053.Reach == 32 && d053.MergedZones == 33,
                $"AltarsState 0.5.3 with {pad} zero pad byte(s)");
        }
        Check(Decode<AltarsState>(PadFrame(stateOld)).Reach == -1 &&
              Decode<AltarsState>(PadFrame(state052)).MergedZones == -1 &&
              Decode<AltarsState>(PadFrame(state053)).MergedZones == 33,
            "AltarsState rounded to 4-byte transport frame");
        foreach (var bad in new[] { 1, 2, 3 })
        {
            Reject(() => Decode<AltarsState>(PadGarbage(stateOld, bad)), $"AltarsState pre-0.5.2 rejects {bad} non-zero trailing byte(s)");
            Reject(() => Decode<AltarsState>(PadGarbage(state052, bad)), $"AltarsState 0.5.2 rejects {bad} non-zero trailing byte(s)");
            // after the last field this version knows: a later version's own, however small
            Check(Decode<AltarsState>(PadGarbage(state053, bad)).MergedZones == 33, $"AltarsState 0.5.3 leaves {bad} byte(s) of a later version alone");
        }
        // Truncated 4-byte reach after pre-0.5.2 state is still refused (not padding: length > 3).
        Reject(() => Decode<AltarsState>([.. stateOld, .. BitConverter.GetBytes(32)]), "AltarsState rejects truncated 4-byte reach");

        // ---- AltarsRequest: pre-0.5.2 (7 settings = 33 B -> 3 pad bytes on real transport), 0.5.2+ (8 settings = 37 B -> 3 pad bytes)
        var reqOld = Bytes(new AltarsRequest(AltarsAction.SaveSettings, [16, 0, 0, 0, 0, 1, 100], 0));
        var reqNow = Bytes(new AltarsRequest(AltarsAction.SaveSettings, [16, 0, 0, 0, 0, 1, 100, 48], 0));
        Check(reqOld.Length == 33 && reqNow.Length == 37, "AltarsRequest raw lengths are 1 mod 4 (always padded by 3 bytes on real transport)");
        foreach (var pad in new[] { 0, 1, 2, 3 })
        {
            var dOld = Decode<AltarsRequest>(PadZeros(reqOld, pad));
            Check(dOld.Settings[SettingIndex.PlaceReach] == SettingIndex.NotSent,
                $"AltarsRequest pre-0.5.2 with {pad} zero pad byte(s)");
            var dNow = Decode<AltarsRequest>(PadZeros(reqNow, pad));
            Check(dNow.Settings[SettingIndex.PlaceReach] == 48,
                $"AltarsRequest 0.5.2+ with {pad} zero pad byte(s)");
        }
        Check(Decode<AltarsRequest>(PadFrame(reqOld)).Settings[SettingIndex.PlaceReach] == SettingIndex.NotSent &&
              Decode<AltarsRequest>(PadFrame(reqNow)).Settings[SettingIndex.PlaceReach] == 48,
            "AltarsRequest rounded to 4-byte transport frame");
        foreach (var bad in new[] { 1, 2, 3 })
        {
            Reject(() => Decode<AltarsRequest>(PadGarbage(reqOld, bad)), $"AltarsRequest pre-0.5.2 rejects {bad} non-zero trailing byte(s)");
            Check(Decode<AltarsRequest>(PadGarbage(reqNow, bad)).Settings[SettingIndex.PlaceReach] == 48, $"AltarsRequest 0.5.2+ leaves {bad} byte(s) of a later version alone");
        }

        // ---- PreviewZones: pre-0.5.2 (no reach), 0.5.2+ (with reach)
        var sizes = PreviewGeometry.GameSizes.ToArray();
        var zonesOld = Bytes(new PreviewZones(9, new WorldPosition(3790, 830, 1430), false, 5, 16, Vector3.Zero, sizes, [], [], -1));
        var zonesNow = Bytes(new PreviewZones(9, new WorldPosition(3790, 830, 1430), false, 5, 16, Vector3.Zero, sizes, [], [], 32));
        foreach (var pad in new[] { 0, 1, 2, 3 })
        {
            Check(Decode<PreviewZones>(PadZeros(zonesOld, pad)).Reach == -1, $"PreviewZones pre-0.5.2 with {pad} zero pad byte(s)");
            Check(Decode<PreviewZones>(PadZeros(zonesNow, pad)).Reach == 32, $"PreviewZones 0.5.2+ with {pad} zero pad byte(s)");
        }
        Check(Decode<PreviewZones>(PadFrame(zonesOld)).Reach == -1 && Decode<PreviewZones>(PadFrame(zonesNow)).Reach == 32,
            "PreviewZones rounded to 4-byte transport frame");
        foreach (var bad in new[] { 1, 2, 3 })
        {
            Reject(() => Decode<PreviewZones>(PadGarbage(zonesOld, bad)), $"PreviewZones pre-0.5.2 rejects {bad} non-zero trailing byte(s)");
            Check(Decode<PreviewZones>(PadGarbage(zonesNow, bad)).Reach == 32, $"PreviewZones 0.5.2+ leaves {bad} byte(s) of a later version alone");
        }

        // ---- PreviewProbe: pre-0.5.2 (34 B -> 2 pad bytes), 0.5.2+ (38 B -> 2 pad bytes)
        var probeOld = Bytes(new PreviewProbe(4, true, new WorldPosition(1, 2, 3), ProbeVerdict.Valid, 7.2f, -1));
        var probeNow = Bytes(new PreviewProbe(4, true, new WorldPosition(1, 2, 3), ProbeVerdict.Valid, 20.5f, 32));
        Check(probeOld.Length == 34 && probeNow.Length == 38, "PreviewProbe raw lengths are 2 mod 4 (always padded by 2 bytes on real transport)");
        foreach (var pad in new[] { 0, 1, 2, 3 })
        {
            Check(Decode<PreviewProbe>(PadZeros(probeOld, pad)).Reach == -1, $"PreviewProbe pre-0.5.2 with {pad} zero pad byte(s)");
            Check(Decode<PreviewProbe>(PadZeros(probeNow, pad)).Reach == 32, $"PreviewProbe 0.5.2+ with {pad} zero pad byte(s)");
        }
        Check(Decode<PreviewProbe>(PadFrame(probeOld)).Reach == -1 && Decode<PreviewProbe>(PadFrame(probeNow)).Reach == 32,
            "PreviewProbe rounded to 4-byte transport frame");
        foreach (var bad in new[] { 1, 2, 3 })
        {
            Reject(() => Decode<PreviewProbe>(PadGarbage(probeOld, bad)), $"PreviewProbe pre-0.5.2 rejects {bad} non-zero trailing byte(s)");
            Check(Decode<PreviewProbe>(PadGarbage(probeNow, bad)).Reach == 32, $"PreviewProbe 0.5.2+ leaves {bad} byte(s) of a later version alone");
        }

        // ---- Fixed-end messages also survive 0..3 zero pad bytes
        var askWithSink = Bytes(new PreviewAsk(PreviewAskKind.Probe, 7, new WorldPosition(100, 50, 100), 0.5f));
        foreach (var pad in new[] { 0, 1, 2, 3 })
            Check(Decode<PreviewAsk>(PadZeros(askWithSink, pad)).Sink == 0.5f, $"PreviewAsk with sink and {pad} zero pad byte(s)");
        foreach (var bad in new[] { 1, 2, 3 })
            Reject(() => Decode<PreviewAsk>(PadGarbage(askWithSink, bad)), $"PreviewAsk with sink rejects {bad} non-zero trailing byte(s)");

        return n;
    }
}
