"""Stream the Shoon voice as length-prefixed 24 kHz, mono, 16-bit PCM.

Inference adapted from the Nara Mini v1 contributors' synthesize.py.
See the bundled Apache 2.0 LICENSE and NOTICE. This adaptation yields
each completed passage instead of concatenating the entire utterance.
"""

import json
import struct
import sys
from pathlib import Path

import numpy as np
import onnxruntime as ort

from frontend.english import to_tokens
from frontend.my_numbers import verbalize
from frontend.nara_frontend import phonemize, prepare_names
from synthesize import split_speech

PAUSE_BYTES = bytes(4800 * 2)


def synthesize_chunks(model_folder, text):
    metadata = json.loads((model_folder / "voice.json").read_text(encoding="utf-8"))
    centers = np.asarray(metadata["centers"])

    options = ort.SessionOptions()
    options.intra_op_num_threads = 4
    options.inter_op_num_threads = 1
    encoder = ort.InferenceSession(
        str(model_folder / "encoder.onnx"), options, providers=["CPUExecutionProvider"]
    )
    decoder = ort.InferenceSession(
        str(model_folder / "decoder.onnx"), options, providers=["CPUExecutionProvider"]
    )

    for piece in split_speech(verbalize(text)):
        chars = phonemize(to_tokens(prepare_names(piece)))
        tokens = [metadata["vocab"][char] for char in chars if char in metadata["vocab"]]
        if not tokens:
            raise ValueError("A passage produced no phonemes")
        if len(tokens) > 508:
            raise ValueError("A passage exceeds the phoneme context limit")

        index = int(np.argmin(np.abs(centers - len(tokens))))
        style = np.asarray([metadata["styles"][index]], dtype=np.float32)
        durations, prosody, encoded_text = encoder.run(
            ["durations", "prosody", "text"],
            {"tokens": np.asarray([[0, *tokens, 0]], dtype=np.int64), "style": style},
        )
        if durations.min() < 1 or not 1 <= durations.sum() <= 20000:
            raise ValueError("Invalid predicted duration")

        samples = decoder.run(
            None,
            {
                "prosody": np.repeat(prosody, durations[0], axis=2),
                "text": np.repeat(encoded_text, durations[0], axis=2),
                "style": style,
            },
        )[0].reshape(-1)
        if samples.size < 2400 or not np.isfinite(samples).all():
            raise ValueError("The model produced invalid audio")

        yield (np.clip(samples, -1, 1) * 32767).astype("<i2").tobytes()


def main():
    text = sys.stdin.buffer.read().decode("utf-8")
    model = Path(__file__).resolve().parent / "onnx" / "shoon"
    output = sys.stdout.buffer
    for index, chunk in enumerate(synthesize_chunks(model, text)):
        pause = PAUSE_BYTES if index else b""
        output.write(struct.pack("<I", len(pause) + len(chunk)))
        output.write(pause)
        output.write(chunk)
        output.flush()


if __name__ == "__main__":
    main()
