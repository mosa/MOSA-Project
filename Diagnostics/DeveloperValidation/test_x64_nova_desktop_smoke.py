# Copyright (c) MOSA Project. Licensed under the New BSD License.

import unittest

from X64NovaDesktopSmoke import cpu_monitor_text_position


class CpuMonitorLayoutTests(unittest.TestCase):
    def test_positions_for_current_startup_layout(self):
        self.assertEqual(cpu_monitor_text_position(1280, 800), (720, 329))
        self.assertEqual(cpu_monitor_text_position(1920, 1080), (1360, 350))
        self.assertEqual(cpu_monitor_text_position(640, 480), (336, 169))

    def test_small_monitor_does_not_display_topology(self):
        self.assertIsNone(cpu_monitor_text_position(320, 240))


if __name__ == "__main__":
    unittest.main()
