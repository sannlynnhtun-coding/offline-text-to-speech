import sys
import wave
from pathlib import Path

from synthesize import synthesize


def main():
    text = sys.stdin.buffer.read().decode("utf-8")
    model = Path(__file__).resolve().parent / "onnx" / "shoon"
    samples = synthesize(model, text)
    with wave.open(sys.argv[1], "wb") as output:
        output.setparams((1, 2, 24000, 0, "NONE", "not compressed"))
        output.writeframes((samples * 32767).astype("<i2").tobytes())


if __name__ == "__main__":
    main()
