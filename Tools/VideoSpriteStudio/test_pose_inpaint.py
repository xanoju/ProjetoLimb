import unittest

import numpy as np
from PIL import Image

from pose_inpaint import MATTE, compose, part_foreground


class CompletionTest(unittest.TestCase):
    def test_part_keeps_visible_pixels_and_rejects_matte_and_disconnected_art(self):
        original = Image.new("RGBA", (24, 24))
        original.paste((110, 80, 40, 253), (3, 7, 7, 16))
        prediction = Image.new("RGB", original.size, MATTE)
        prediction.paste((102, 75, 40), (7, 7, 12, 16))
        prediction.paste((22, 40, 50), (17, 10, 20, 14))
        mask = Image.new("L", original.size)
        mask.paste(255, (6, 6, 21, 18))

        layer, composed, metrics = compose(original, prediction, mask, (0, 0, 24, 24), (24, 24), True)

        self.assertEqual(layer.getpixel((8, 10)), (102, 75, 40, 255))
        self.assertEqual(layer.getpixel((14, 10))[3], 0)
        self.assertEqual(layer.getpixel((18, 10))[3], 0)
        self.assertEqual(composed.getpixel((6, 10)), original.getpixel((6, 10)))
        self.assertEqual(metrics["changed_outside_mask"], 0)

    def test_short_notch_gets_foreground_color_within_the_mask(self):
        original = Image.new("RGBA", (24, 24))
        original.paste((130, 90, 52, 255), (3, 6, 7, 18))
        prediction = Image.new("RGB", original.size, MATTE)
        prediction.paste((130, 90, 52), (7, 6, 12, 18))
        prediction.putpixel((11, 12), MATTE)
        weights = np.zeros((24, 24), np.uint8)
        weights[6:18, 7:12] = 255

        revised, alpha = part_foreground(original, prediction, weights)

        self.assertEqual(alpha.getpixel((11, 12)), 255)
        self.assertEqual(revised.getpixel((11, 12)), (130, 90, 52))
        self.assertEqual(alpha.getpixel((12, 12)), 0)

    def test_current_pose_repair_keeps_its_exact_input_alpha_contract(self):
        original = Image.new("RGBA", (8, 8), (11, 21, 31, 0))
        prediction = Image.new("RGB", original.size, MATTE)
        mask = Image.new("L", original.size)
        mask.putpixel((2, 3), 127)

        layer, composed, _ = compose(original, prediction, mask, (0, 0, 8, 8), (8, 8))

        self.assertEqual(layer.getchannel("A").tobytes(), mask.tobytes())
        self.assertEqual(composed.getpixel((0, 0)), (11, 21, 31, 0))


if __name__ == "__main__":
    unittest.main()
