# 可选的本地题材识别

此目录提供 Windows Machine Learning 适配器，目标环境为 x64 Windows 10 或 11 和 .NET Framework 4.8。构建脚本使用系统自带的 C# 编译器和 WinMD 元数据，无需 NuGet 或额外运行库。

在此目录中执行以下命令，再将编译结果和可选模型放在应用程序旁边。宿主编译时使用 /platform:x64 和 /r:Vision.dll。

~~~powershell
.\Build-Vision.ps1
.\Get-VisionModel.ps1
~~~

- 构建脚本只生成 Vision.dll。下载脚本需要用户主动运行，可通过 -Destination 指定已存在的安装目录。应用运行时不会自动下载模型。
- 模型采用 ONNX Model Zoo 发布的 [MobileNetV2-12 FP32](https://github.com/onnx/models/tree/main/validated/vision/classification/mobilenet)，[模型说明](https://raw.githubusercontent.com/onnx/models/main/validated/vision/classification/mobilenet/README.md)列明 [Apache 2.0](https://github.com/onnx/models/blob/main/LICENSE)。它在 ImageNet 的 1000 类上训练，适合辅助比较照片题材。发布源代码时不附带模型、第三方图片和二进制文件。
- [下载地址](https://media.githubusercontent.com/media/onnx/models/main/validated/vision/classification/mobilenet/model/mobilenetv2-12.onnx)对应的 [Git LFS 指针](https://raw.githubusercontent.com/onnx/models/main/validated/vision/classification/mobilenet/model/mobilenetv2-12.onnx)标注文件长度为 13,964,571 字节。下载和推理前均核验 SHA-256。
- SHA-256 为 C0C3F76D93FA3FD6580652A45618618A220FCED18BABF65774ED169DE0432AD5。

Vision.Encode(path) 在本机 CPU 上读取图片的全图和中心裁切，融合分类分数，返回 1000 维单位向量。两个有效向量的点积即余弦相似度。Vision.Labels(vector) 给出粗粒度中文标签，可能为空。题材识别具有不确定性，尤其是夜景、抽象图、非摄影类作品及训练类别以外的画面。在缺少模型、完整性检查不通过或推理失败时，Encode 返回空数组，调用方应改用其他特征。此模块不上传图片，不记录路径。
