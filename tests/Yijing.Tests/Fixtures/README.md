# Offline OCR fixture

ocr-bilingual.png is a generated 720 x 210 pixel test image containing
"Hello portable world" and "离线中文识别" in that order. It contains no screenshot
or user data. Fixed pixels make OCR acceptance independent of fonts installed
on the test machine. The test expects two reading regions within image bounds;
it does not involve an API Key or any network requests.
