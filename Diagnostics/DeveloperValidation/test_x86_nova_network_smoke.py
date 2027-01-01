# Copyright (c) MOSA Project. Licensed under the New BSD License.

import unittest

from X86NovaNetworkSmoke import validate_output


class NetworkSmokeOutputTests(unittest.TestCase):
    def output(self, static=False):
        records = [
            'M1 I network device.selected name="Intel82540EM"',
            'M1 I network ' + ('dhcp.static_fallback.configured' if static else 'dhcp.lease_acquired'),
            'M1 I network configuration.address ipv4=10.0.2.15',
            'M1 I network configuration.subnet_mask ipv4=255.255.255.0',
            'M1 I network configuration.gateway ipv4=10.0.2.2',
            'M1 I network configuration.dns_server ipv4=10.0.2.3',
            'M1 D network arp.received operation="reply"',
            'M1 I network ping.passed',
            'M1 I network udp.echo.passed',
            'M1 I network udp.burst.passed echoed=255',
            'M1 D network metric name="malformed_drops" value=0',
            'M1 D network metric name="bad_checksum_drops" value=0',
            'M1 D network metric name="pool_in_use" value=0',
            'NETWORK-PROBE: DNS address 1',
            'M1 I network probe.complete',
            'NETWORK-PROBE: done',
        ]
        for name in ('device_rx_packets', 'ethernet_rx_packets', 'device_rx_bytes',
                     'ethernet_rx_bytes', 'device_tx_packets', 'ethernet_tx_packets',
                     'device_tx_bytes', 'ethernet_tx_bytes'):
            records.append('M1 D network metric name="' + name + '" value=10')
        return '\n'.join(records) + '\n'

    def test_dhcp_and_static_outputs(self):
        for static in (False, True):
            with self.subTest(static=static):
                validate_output(self.output(static), 'Intel82540EM', static)

    def test_extra_raw_transmission_is_counted_exactly(self):
        output = self.output().replace('name="device_tx_packets" value=10', 'name="device_tx_packets" value=11')
        output = output.replace('name="device_tx_bytes" value=10', 'name="device_tx_bytes" value=70')
        validate_output(output, 'Intel82540EM', False, 1, 60)
        with self.assertRaises(RuntimeError):
            validate_output(output, 'Intel82540EM', False)
        with self.assertRaises(RuntimeError):
            validate_output(output, 'Intel82540EM', False, 1, 59)

    def test_missing_result_and_counter_mismatch_fail(self):
        with self.assertRaises(RuntimeError):
            validate_output(self.output().replace('M1 I network ping.passed', ''), 'Intel82540EM', False)
        with self.assertRaises(RuntimeError):
            validate_output(self.output().replace('name="device_rx_packets" value=10', 'name="device_rx_packets" value=9'), 'Intel82540EM', False)
        with self.assertRaises(RuntimeError):
            validate_output(self.output() + '##KILL##\n', 'Intel82540EM', False)


if __name__ == '__main__':
    unittest.main()
