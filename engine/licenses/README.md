# 随附组件

| 文件 | 来源 | 许可证 |
|---|---|---|
| `model.int8.onnx`、`tokens.txt` | SenseVoiceSmall 语音识别模型，作者：阿里巴巴集团 FunASR / FunAudioLLM 团队，<https://github.com/FunAudioLLM/SenseVoice>。由 sherpa-onnx 项目转换为 ONNX int8 格式（sherpa-onnx-sense-voice-zh-en-ja-ko-yue-int8-2024-07-17），本项目只把模型文件切成 10 段（`.part01` 到 `.part10`），安装时合并还原，内容未改动 | FunASR Model Open Source License 1.1 |
| `sherpa-onnx-c-api.dll` | sherpa-onnx 2.0.4，<https://github.com/k2-fsa/sherpa-onnx> | Apache-2.0 |
| `onnxruntime.dll` | ONNX Runtime，<https://github.com/microsoft/onnxruntime> | MIT |

许可证全文在本文件夹。
