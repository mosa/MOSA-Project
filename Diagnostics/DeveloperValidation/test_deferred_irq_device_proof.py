# Copyright (c) MOSA Project. Licensed under the New BSD License.

import unittest
from unittest.mock import patch

from DeferredIrqDeviceProof import validate_ioapic


def proof_output():
    lines = ["ioapic.proof.target gsi=11 vector=43 slot=1 apic_id=1",
             "ioapic.proof.masked_traffic tx_packets=1",
             "ioapic.proof.unmasked gsi=11 vector=43"]
    for phase in ("before", "masked", "complete"):
        for slot in range(4):
            count = 5 if phase == "complete" and slot == 1 else 0
            lines.append(f"ioapic.proof phase={phase} slot={slot} vector=43 delivered={count} "
                         f"claimed={count} unclaimed=0 eoi={count}")
    for slot in range(4):
        lines.append(f"ioapic.proof.shared slot={slot} calls={5 if slot == 1 else 0}")
    lines.append("ioapic.proof.observed slot=0 vector=34 delivered=2 claimed=2 unclaimed=0 eoi=2")
    lines.append("ioapic.proof.observed slot=1 vector=43 delivered=5 claimed=5 unclaimed=0 eoi=5")
    lines.append("ioapic.proof.shared_devices gsi=11 count=2")
    for function in (0, 1):
        lines.append(f"M1 I pci device.discovered bus=0x0 slot=0x3 function=0x{function} vendor=0x8086 device=0x100E class=0x2 irq=0xB")
    for phase in ("before", "first", "second"):
        for slot in range(4):
            first = 1 if slot == 1 and phase != "before" else 0
            second = 1 if slot == 1 and phase == "second" else 0
            lines.append(f"ioapic.proof.device_claims phase={phase} slot={slot} first={first} second={second}")
    return "\n".join(lines) + "\n"


class IoApicProofValidationTests(unittest.TestCase):
    @patch("DeferredIrqDeviceProof.validate_output")
    def test_valid_proof(self, network_validation):
        output = proof_output()
        validate_ioapic(output, 4, True)
        network_validation.assert_called_once_with(output, "Intel82540EM", False, 1, 60)

    @patch("DeferredIrqDeviceProof.validate_output")
    def test_rejects_missing_shared_device_evidence(self, network_validation):
        output = proof_output()
        changes = (
            ("ioapic.proof.shared_devices gsi=11 count=2", ""),
            ("function=0x1 vendor=0x8086", "function=0x2 vendor=0x8086"),
            ("function=0x1 vendor=0x8086 device=0x100E class=0x2 irq=0xB",
             "function=0x1 vendor=0x8086 device=0x100E class=0x2 irq=0xA"),
            ("phase=first slot=1 first=1 second=0", "phase=first slot=1 first=0 second=0"),
            ("phase=first slot=1 first=1 second=0", "phase=first slot=1 first=1 second=1"),
            ("phase=second slot=1 first=1 second=1", "phase=second slot=1 first=1 second=0"),
            ("phase=second slot=0 first=0 second=0", "phase=second slot=0 first=0 second=1"),
        )
        for old, new in changes:
            with self.subTest(change=old):
                with self.assertRaises(RuntimeError):
                    validate_ioapic(output.replace(old, new), 4, True)
        network_validation.assert_not_called()

    @patch("DeferredIrqDeviceProof.validate_output")
    def test_rejects_missing_or_inconsistent_evidence(self, network_validation):
        output = proof_output()
        changes = (
            ("masked_traffic tx_packets=1", "masked_traffic tx_packets=0"),
            ("phase=masked slot=1 vector=43 delivered=0 claimed=0 unclaimed=0 eoi=0",
             "phase=masked slot=1 vector=43 delivered=1 claimed=1 unclaimed=0 eoi=1"),
            ("phase=complete slot=1 vector=43 delivered=5 claimed=5 unclaimed=0 eoi=5",
             "phase=complete slot=1 vector=43 delivered=5 claimed=5 unclaimed=0 eoi=4"),
            ("phase=complete slot=0 vector=43 delivered=0 claimed=0 unclaimed=0 eoi=0",
             "phase=complete slot=0 vector=43 delivered=1 claimed=1 unclaimed=0 eoi=1"),
            ("ioapic.proof.shared slot=1 calls=5", "ioapic.proof.shared slot=1 calls=4"),
            ("ioapic.proof.observed slot=0 vector=34", "ioapic.proof.observed slot=2 vector=34"),
            ("ioapic.proof.unmasked gsi=11 vector=43", ""),
        )
        for old, new in changes:
            with self.subTest(change=old):
                with self.assertRaises(RuntimeError):
                    validate_ioapic(output.replace(old, new), 4)
        network_validation.assert_not_called()


if __name__ == "__main__":
    unittest.main()
