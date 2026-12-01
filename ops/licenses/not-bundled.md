## Downloaded at first start, not bundled

The Mac app doesn't contain these. On first start (Settings → Storage → *Re-download* does it again) it downloads them
from their publishers into `~/Library/Application Support/Ollo/stt`, checks each against a SHA-256 sum that ships in
the app, and runs them as separate programs. The server image downloads the same models (and sherpa-onnx's Linux
tools) while it is built, checked against `ops/docker/models.sha256`.

### sherpa-onnx's command-line tools

[sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) 2.0.3 by the Next-gen Kaldi team, Apache License 2.0. Its
archive includes [onnxruntime](https://onnxruntime.ai) (MIT License, with its own third-party notices, printed
under License texts for the copy in the server).

### The speech models

| Model | Used for | By | License |
|---|---|---|---|
| [Parakeet TDT 0.6B v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) | The words | NVIDIA | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) |
| [pyannote segmentation 3.0](https://huggingface.co/pyannote/segmentation-3.0) | Who speaks when | pyannote (Hervé Bredin and contributors) | MIT |
| [3D-Speaker CAM++, VoxCeleb, 16 kHz](https://github.com/modelscope/3D-Speaker) | Telling voices apart | Alibaba's 3D-Speaker project | Apache License 2.0 |
| [Silero VAD](https://github.com/snakers4/silero-vad) | Finding speech, for live text | Silero Team | MIT |

**Parakeet TDT 0.6B v3** is by NVIDIA, under the Creative Commons Attribution 4.0 International License
(https://creativecommons.org/licenses/by/4.0/). Changes: Ollo uses the sherpa-onnx project's export of the model to
ONNX, quantized to int8 (`sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8`). Ollo doesn't change it further.

All four come from [sherpa-onnx's releases](https://github.com/k2-fsa/sherpa-onnx/releases), which converted them to
ONNX.

### ffmpeg and ffprobe

The Mac app downloads ffmpeg and ffprobe 9.1 for Apple silicon from
[ffmpeg.martin-riedl.de](https://ffmpeg.martin-riedl.de), checked against a pinned SHA-256, and runs them as separate
programs; Ollo doesn't link them. Those builds include GPL components (such as x264 and x265), so they are under
the [GNU GPL](https://www.gnu.org/licenses/gpl-3.0.html); their source is at [ffmpeg.org](https://ffmpeg.org) and the
build site lists its configuration. The server image installs Ubuntu's `ffmpeg` package, under the licenses in its
`/usr/share/doc/*/copyright` files. Ollo never ships ffmpeg inside the app or the disk image: doing so would bring
the GPL's duties to whoever hands it out.

### The server image's base

The server image is built on Microsoft's .NET images and Ubuntu, whose packages carry their own licenses in
`/usr/share/doc` inside the image. Ollo publishes no image: you build it yourself.

## Installed by you, never bundled

[BlackHole](https://existential.audio/blackhole/) (GPL-3.0), the loopback device for recording the other side of a
call, is installed by you (`brew install blackhole-2ch`, or from its site). Ollo only links to it and never
includes it.
