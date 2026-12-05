using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;

public static class WitheredWorldFullTest {
    [DllImport("kernel32", SetLastError=true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32", SetLastError=true)]
    static extern IntPtr VirtualAllocEx(IntPtr process, IntPtr address, UIntPtr size, uint type, uint protect);
    [DllImport("kernel32", SetLastError=true)]
    static extern bool VirtualFreeEx(IntPtr process, IntPtr address, UIntPtr size, uint type);
    [DllImport("kernel32", SetLastError=true)]
    static extern bool VirtualProtectEx(IntPtr process, IntPtr address, UIntPtr size, uint protect, out uint old);
    [DllImport("kernel32", SetLastError=true)]
    static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] bytes, UIntPtr size, out UIntPtr count);
    [DllImport("kernel32", SetLastError=true)]
    static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] bytes, UIntPtr size, out UIntPtr count);
    [DllImport("kernel32", SetLastError=true)]
    static extern bool FlushInstructionCache(IntPtr process, IntPtr address, UIntPtr size);
    [DllImport("ntdll")] static extern int NtSuspendProcess(IntPtr process);
    [DllImport("ntdll")] static extern int NtResumeProcess(IntPtr process);


    const int Page = 4096;
    static readonly byte[] Original = { 0x80, 0x79, 0x08, 0x00, 0x48, 0x8B, 0xEA, 0x48, 0x8B, 0xD9, 0x0F, 0x44, 0x71, 0x14 };
    static readonly byte[] Jump = { 0xFF, 0x25, 0, 0, 0, 0 };

    static void Check(bool success, string operation) {
        if (!success) throw new Win32Exception(Marshal.GetLastWin32Error(), operation);
    }
    static void CheckNt(int status, string operation) {
        if (status != 0) throw new InvalidOperationException(operation + " 0x" + status.ToString("X8"));
    }
    static byte[] Read(IntPtr process, IntPtr address, int size) {
        byte[] bytes = new byte[size];
        UIntPtr count;
        Check(ReadProcessMemory(process, address, bytes, (UIntPtr)size, out count) && count.ToUInt64() == (ulong)size, "ReadProcessMemory");
        return bytes;
    }
    static void Write(IntPtr process, IntPtr address, byte[] bytes) {
        UIntPtr count;
        Check(WriteProcessMemory(process, address, bytes, (UIntPtr)bytes.Length, out count) && count.ToUInt64() == (ulong)bytes.Length, "WriteProcessMemory");
    }
    static void Protect(IntPtr process, IntPtr address, int size, uint protection, out uint old) {
        Check(VirtualProtectEx(process, address, (UIntPtr)size, protection, out old), "VirtualProtectEx");
    }
    static void Flush(IntPtr process, IntPtr address, int size) {
        Check(FlushInstructionCache(process, address, (UIntPtr)size), "FlushInstructionCache");
    }

    internal const int Standard = 100 | (100 << 9) | (100 << 16);
    const uint Version = 0x54445146;

    private static readonly byte[] DamageContext = Hex(
        "48 89 5c 24 10 48 89 6c 24 18 48 89 74 24 20 57 41 56 41 57 48 83 ec 20 83 39 00 b8 28 00 00 00 " +
        "8b 71 14 41 be 10 00 00 00 44 0f 45 f0 49 8b f8 f7 de 4d 03 f0 80 79 08 00 48 8b ea 48 8b d9 0f " +
        "44 71 14 80 79 2c 00 74 17 48 8b 41 28 49 89 80 8c 01 00 00 0f 10 41 38 41 0f 11 80 94 01 00 00");
    private static readonly byte[] Resolver = Hex(
        "48 83 ec 28 4c 63 02 45 33 c9 4c 63 52 04 41 83 f8 02 4d 0f 42 c8 45 33 c0 41 83 fa 02 4d 0f 42 c2 " +
        "4a 8b 04 c9 4e 8b 4c c0 20 4c 0f bf 42 08 49 8b 51 08 45 85 c0 78 10 49 8b 49 10 48 2b ca 48 c1 f9 04 " +
        "4c 3b c1 72 03 45 33 c0 49 8b 41 10 48 2b c2 41 8b c8 48 c1 f8 04 48 3b c1 76 0c 48 03 c9 48 8b 04 ca 48 83 c4 28 c3");
    private static readonly byte[] ResolverCall = Hex("48 8d 51 10 48 8b 48 08 e9");

    private sealed class Section {
        public int Rva, Length, Offset, RawLength;
        public uint Flags;
    }

    private static byte[] Hex(string text) {
        return text.Split(' ').Select(value => Convert.ToByte(value, 16)).ToArray();
    }

    private static bool BytesMatch(byte[] image, int start, byte[] pattern) {
        if (start < 0 || start > image.Length - pattern.Length) return false;
        for (int i = 0; i < pattern.Length; i++)
            if (image[start + i] != pattern[i]) return false;
        return true;
    }

    private static int UniqueMatch(byte[] image, Section code, byte[] pattern) {
        int result = -1;
        int end = code.Offset + code.RawLength - pattern.Length;
        for (int cursor = code.Offset; cursor <= end; cursor++) {
            if (image[cursor] != pattern[0] || !BytesMatch(image, cursor, pattern)) continue;
            if (result != -1) throw new InvalidOperationException("More than one copy of the expected battle code was found.");
            result = cursor;
        }
        return result;
    }

    public static int[] InspectFile(byte[] file) {
        if (file.Length < 64 || BitConverter.ToUInt16(file, 0) != 0x5a4d)
            throw new InvalidOperationException("The selected game is not a Windows EXE.");
        int pe = BitConverter.ToInt32(file, 60);
        if (pe < 64 || pe > file.Length - 26 || BitConverter.ToUInt32(file, pe) != 0x4550 ||
            BitConverter.ToUInt16(file, pe + 4) != 0x8664 || BitConverter.ToUInt16(file, pe + 24) != 0x20b)
            throw new InvalidOperationException("Expected a 64-bit Windows game EXE.");
        int count = BitConverter.ToUInt16(file, pe + 6);
        int headers = pe + 24 + BitConverter.ToUInt16(file, pe + 20);
        if (count < 1 || count > 96 || headers > file.Length - count * 40)
            throw new InvalidOperationException("The game EXE has invalid section headers.");

        var sections = new System.Collections.Generic.List<Section>();
        for (int i = 0; i < count; i++) {
            int header = headers + i * 40;
            var section = new Section {
                Length = BitConverter.ToInt32(file, header + 8),
                Rva = BitConverter.ToInt32(file, header + 12),
                RawLength = BitConverter.ToInt32(file, header + 16),
                Offset = BitConverter.ToInt32(file, header + 20),
                Flags = BitConverter.ToUInt32(file, header + 36)
            };
            if (section.Length < 0 || section.Rva < 0 || section.Offset < 0 ||
                section.RawLength < 0 || section.Offset > file.Length - section.RawLength)
                throw new InvalidOperationException("The game EXE has invalid section bounds.");
            sections.Add(section);
        }
        var executable = sections.Where(section => (section.Flags & 0xa0000000u) == 0x20000000u).ToArray();
        int damage = -1;
        int resolver = -1;
        foreach (Section section in executable) {
            int hp = UniqueMatch(file, section, DamageContext);
            int roster = UniqueMatch(file, section, Resolver);
            if ((damage >= 0 && hp >= 0) || (resolver >= 0 && roster >= 0))
                throw new InvalidOperationException("More than one executable section matched the battle code.");
            if (hp >= 0) damage = section.Rva + hp - section.Offset;
            if (roster >= 0) resolver = section.Rva + roster - section.Offset;
        }
        if (damage < 0)
            throw new InvalidOperationException("The expected HP routine was absent or ambiguous.");
        if (resolver < 0)
            throw new InvalidOperationException("The expected battle roster resolver was absent or ambiguous.");

        int state = -1;
        foreach (Section code in executable)
        for (int cursor = code.Offset; cursor <= code.Offset + code.RawLength - 20; cursor++) {
            if (file[cursor] != 0x48 || file[cursor + 1] != 0x8b || file[cursor + 2] != 0x05 ||
                !BytesMatch(file, cursor + 7, ResolverCall)) continue;
            int wrapperRva = code.Rva + cursor - code.Offset;
            if ((long)wrapperRva + 20 + BitConverter.ToInt32(file, cursor + 16) != resolver) continue;
            long candidate = (long)wrapperRva + 7 + BitConverter.ToInt32(file, cursor + 3);
            bool writable = sections.Any(section => (section.Flags & 0x80000000u) != 0 &&
                candidate >= section.Rva && candidate + 8 <= (long)section.Rva + section.Length);
            if (!writable || (state != -1 && candidate != state))
                throw new InvalidOperationException("The battle state address could not be verified.");
            state = (int)candidate;
        }
        if (state < 0) throw new InvalidOperationException("No reference to the battle state matched.");
        return new[] { damage + 0x35, state };
    }

    private static long ReadPointer(IntPtr process, long address) {
        if (address < 65536) throw new InvalidOperationException("Start a solo battle and wait at the command menu.");
        return BitConverter.ToInt64(Read(process, new IntPtr(address), 8), 0);
    }

    private static void VerifyRoster(IntPtr process, long stateAddress) {
        try {
            long state = ReadPointer(process, stateAddress);
            if (state < 65536) throw new InvalidOperationException();
            long teams = ReadPointer(process, state + 8);
            if (teams < 65536) throw new InvalidOperationException();
            for (int i = 0; i < 2; i++) {
                long team = ReadPointer(process, teams + 8 * i);
                if (team < 65536) throw new InvalidOperationException();
                long roster = ReadPointer(process, team + 0x20);
                if (roster < 65536) throw new InvalidOperationException();
                long first = ReadPointer(process, roster + 8);
                long end = ReadPointer(process, roster + 16);
                if (first < 65536 || end <= first || end - first > 128 || ((end - first) & 15) != 0 ||
                    ReadPointer(process, first) < 65536) throw new InvalidOperationException();
            }
        } catch (Win32Exception) {
            throw new InvalidOperationException("Could not verify both battle teams. Wait at the command menu in a solo battle and retry.");
        } catch (InvalidOperationException) {
            throw new InvalidOperationException("Could not verify both battle teams. Wait at the command menu in a solo battle and retry.");
        }
    }

    private static string Report(int settings, uint hits = 0, uint guard = 0, uint heal = 0) {
        return String.Format("Test rules: {0}\nEnemy damage applied: {1}\nEnemy toughness applied: {2}\nParty healing applied: {3}",
            settings == Standard ? "inactive" : "active", hits, guard, heal);
    }

    public static string Run(int id, IntPtr image, int damageRva, int battleStateRva, int action, byte[] hook) {
        int? requested = null;
        if (action == 1) requested = 250 | (50 << 9) | (50 << 16);
        if (action == 2) requested = Standard;
        uint hits, guard, heal;
        int settings = RunSettings(id, image, damageRva, battleStateRva, requested, hook, out hits, out guard, out heal);
        return Report(settings, hits, guard, heal);
    }

    internal static bool IsValidSettings(int settings) {
        int partyDamage = settings & 0x1ff;
        int enemyDamage = (settings >> 9) & 0x7f;
        int healing = (settings >> 16) & 0x7f;
        return settings >= 0 && settings <= 0x7fffff && partyDamage >= 100 && partyDamage <= 500 &&
            enemyDamage >= 10 && enemyDamage <= 100 && healing <= 100;
    }

    internal static int RunSettings(int id, IntPtr image, int damageRva, int battleStateRva, int? requested,
        byte[] hook, out uint hits, out uint guard, out uint heal) {
        int settings = requested.GetValueOrDefault(Standard);
        if (!IsValidSettings(settings)) throw new ArgumentOutOfRangeException("requested");
        hits = guard = heal = 0;
        IntPtr process = OpenProcess(requested.HasValue ? 0x838u : 0x10u, false, id);
        Check(process != IntPtr.Zero, "OpenProcess");
        try {
            IntPtr site = IntPtr.Add(image, damageRva);
            byte[] current = Read(process, site, Original.Length);
            if (!current.SequenceEqual(Original)) {
                if (!current.Take(Jump.Length).SequenceEqual(Jump))
                    throw new InvalidOperationException("The running HP routine differs from the EXE.");
                IntPtr data = IntPtr.Add(new IntPtr(BitConverter.ToInt64(current, 6)), Page);
                byte[] info = Read(process, data, 20);
                if (BitConverter.ToUInt32(info, 0) != Version)
                    throw new InvalidOperationException("Another mod has changed the battle routine.");
                int active = BitConverter.ToInt32(info, 4);
                if (!IsValidSettings(active))
                    throw new InvalidOperationException("Could not verify the current battle rules. Restart the game.");
                if (requested.HasValue && active != settings) {
                    if (settings != Standard) VerifyRoster(process, image.ToInt64() + battleStateRva);
                    Write(process, IntPtr.Add(data, 4), BitConverter.GetBytes(settings));
                    active = BitConverter.ToInt32(Read(process, IntPtr.Add(data, 4), 4), 0);
                    if (active != settings) throw new InvalidOperationException("Could not verify the selected rules.");
                }
                hits = BitConverter.ToUInt32(info, 8);
                guard = BitConverter.ToUInt32(info, 12);
                heal = BitConverter.ToUInt32(info, 16);
                return active;
            }
            if (settings == Standard) return Standard;
            VerifyRoster(process, image.ToInt64() + battleStateRva);
            IntPtr memory = VirtualAllocEx(process, IntPtr.Zero, (UIntPtr)(Page * 2), 0x3000, 0x04);
            Check(memory != IntPtr.Zero, "VirtualAllocEx");
            bool keepMemory = false;
            try {
                IntPtr data = IntPtr.Add(memory, Page);
                byte[] info = new byte[20];
                BitConverter.GetBytes(Version).CopyTo(info, 0);
                BitConverter.GetBytes(settings).CopyTo(info, 4);
                Write(process, data, info);

                // Relocate the battle-state pointer, settings and hit counter, and return address.
                BitConverter.GetBytes(IntPtr.Add(image, battleStateRva).ToInt64()).CopyTo(hook, 50);
                foreach (int i in new int[] {143, 219})
                    BitConverter.GetBytes(data.ToInt64()).CopyTo(hook, i);
                BitConverter.GetBytes(IntPtr.Add(site, Original.Length).ToInt64()).CopyTo(hook, 428);
                Write(process, memory, hook);
                uint ignored;
                Protect(process, memory, Page, 0x20, out ignored);
                Flush(process, memory, hook.Length);

                byte[] patch = new byte[Original.Length];
                Jump.CopyTo(patch, 0);
                BitConverter.GetBytes(memory.ToInt64()).CopyTo(patch, Jump.Length);
                CheckNt(NtSuspendProcess(process), "NtSuspendProcess");
                try {
                    if (!Read(process, site, Original.Length).SequenceEqual(current))
                        throw new InvalidOperationException("The battle code changed while the mod was being prepared.");
                    uint old;
                    Protect(process, site, patch.Length, 0x40, out old);
                    try {
                        keepMemory = true;
                        try {
                            Write(process, site, patch);
                            Flush(process, site, patch.Length);
                            if (!Read(process, site, patch.Length).SequenceEqual(patch))
                                throw new InvalidOperationException("Could not verify the patch in memory.");
                        } catch {
                            Write(process, site, current);
                            Flush(process, site, Original.Length);
                            keepMemory = false;
                            throw;
                        }
                    } finally {
                        Protect(process, site, patch.Length, old, out ignored);
                    }
                } finally {
                    CheckNt(NtResumeProcess(process), "NtResumeProcess");
                }
            } finally {
                if (!keepMemory) VirtualFreeEx(process, memory, UIntPtr.Zero, 0x8000);
            }
            return settings;
        } finally {
            CloseHandle(process);
        }
    }
}
