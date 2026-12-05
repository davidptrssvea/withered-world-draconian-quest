"""Check that assembling BattleHook.asm reproduces the embedded v1.3.0 resource."""

from pathlib import Path

from keystone import KS_ARCH_X86, KS_MODE_64, Ks


def main():
    source_dir = Path(__file__).resolve().parent
    assembly = (source_dir / "BattleHook.asm").read_text(encoding="utf-8")
    instructions, _ = Ks(KS_ARCH_X86, KS_MODE_64).asm(assembly)

    # The application fills this placeholder with the game's return address.
    return_address_placeholder = bytes.fromhex("AA BB CC DD EE 01 02 03")
    assembled = bytes(instructions) + return_address_placeholder
    bundled = (source_dir / "FullTestHook.bin").read_bytes()
    if assembled != bundled:
        raise SystemExit("BattleHook.asm did not reproduce FullTestHook.bin.")
    print(f"BattleHook.asm matches FullTestHook.bin ({len(bundled)} bytes).")


if __name__ == "__main__":
    main()
