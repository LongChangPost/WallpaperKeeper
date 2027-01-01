// Optional Windows Machine Learning adapter. No network or persistence.
using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Windows.AI.MachineLearning;

public static class Vision {
    public const string ModelName = "mobilenetv2-12.onnx";
    private const string ModelHash = "C0C3F76D93FA3FD6580652A45618618A220FCED18BABF65774ED169DE0432AD5";
    private const int Size = 224, Plane = Size * Size;
    public static float[] Encode(string path) {
        string net = Path.Combine(Path.GetDirectoryName(typeof(Vision).Assembly.Location), ModelName);
        if (!File.Exists(net) || !File.Exists(path)) return new float[0];
        try {
            using (var sha = SHA256.Create())
            using (var file = File.OpenRead(net)) {
                if (BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "") != ModelHash)
                    return new float[0];
                return Run(path,net);
            }
        } catch (Exception) { return new float[0]; }
    }

    // Two views retain edge detail in panoramas while preserving subject proportions in the crop.
    private static float[] Read(Bitmap src, bool crop) {
        var dst = new float[3 * Plane];
        using (var scaled = new Bitmap(Size, Size, PixelFormat.Format24bppRgb)) {
            using (var g = Graphics.FromImage(scaled)) {
                int w = crop ? Math.Min(src.Width, src.Height) : src.Width;
                int h = crop ? w : src.Height;
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(src,new Rectangle(0,0,Size,Size),
                    new Rectangle((src.Width-w)/2,(src.Height-h)/2,w,h),GraphicsUnit.Pixel);
            }
            BitmapData data = scaled.LockBits(new Rectangle(0,0,Size,Size),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            var bgr = new byte[3 * Plane];
            try { Marshal.Copy(data.Scan0,bgr,0,bgr.Length); }
            finally { scaled.UnlockBits(data); }
            for (int i=0;i<Plane;i++) {
                dst[i] = (bgr[3*i+2]/255f-.485f)/.229f;
                dst[Plane+i] = (bgr[3*i+1]/255f-.456f)/.224f;
                dst[Plane*2+i] = (bgr[3*i]/255f-.406f)/.225f;
            }
        }
        return dst;
    }

    private static float[] Predict(LearningModelSession session, float[] pixels) {
        var binding = new LearningModelBinding(session);
        using(var tensor=TensorFloat.CreateFromArray(new long[]{1,3,Size,Size},pixels)) {
            binding.Bind("input",tensor);
            using(var result=(TensorFloat)session.Evaluate(binding,"").Outputs["output"])
                return result.GetAsVectorView().ToArray();
        }
    }

    private static float[] Run(string path,string net) {
        float[] full,center;
        using(var image=new Bitmap(path)) {
            full=Read(image,false);
            center=Read(image,true);
        }
        using(var model=LearningModel.LoadFromFilePath(net))
        using(var session=new LearningModelSession(model,new LearningModelDevice(LearningModelDeviceKind.Cpu))) {
            var scores=Predict(session,full);
            var zoom=Predict(session,center);
            for(int i=0;i<scores.Length;i++) scores[i]=scores[i]*.55f+zoom[i]*.45f;
            // Unit vectors from a softened distribution over 1,000 ImageNet classes.
            float max=scores.Max();
            double norm=0;
            for(int i=0;i<scores.Length;i++) {
                scores[i]=(float)Math.Exp((scores[i]-max)/4.0);
                norm+=scores[i]*scores[i];
            }
            if(!(norm>0))return new float[0];
            return scores.Select(x=>(float)(x/Math.Sqrt(norm))).ToArray();
        }
    }

    // Coarse suggestions only. Avoid attaching a label when the distribution is diffuse.
    public static string[] Labels(float[] v) {
        if(v==null || v.Length!=1000)return new string[0];
        int top=Array.IndexOf(v,v.Max());
        double total=v.Sum(x=>Math.Pow(x,4));
        if(!(total>0))return new string[0];
        double confidence=Math.Pow(v[top],4)/total;
        if(top<=397 && confidence<.68 && v.Take(398).Sum(x=>Math.Pow(x,4))/total>=.70)
            return new[]{"动物"};
        if(confidence<.30) {
            double landscape=v.Skip(970).Take(11).Sum(x=>Math.Pow(x,4))/total-Math.Pow(v[971],4)/total;
            if(landscape>=.50)return new[]{"自然风光"};
            return new string[0];
        }
        if(top<=397) {
            if((top>=7&&top<=24)||(top>=80&&top<=100)||(top>=127&&top<=146))return new[]{"动物","鸟类"};
            if(top>=151&&top<=268)return new[]{"动物","犬类"};
            if(top>=281&&top<=293)return new[]{"动物","猫科动物"};
            if(top==388)return new[]{"动物","大熊猫"};
            if(top>=300&&top<=326)return new[]{"动物","昆虫"};
            return new[]{"动物"};
        }
        if(top>=924&&top<=969 && top!=958)return new[]{"美食"};
        if(top>=984&&top<=986)return new[]{"花卉"};
        switch(top) {
            case 483: case 497: case 500: case 538: case 663: case 668: case 682: case 698: case 832: case 873: case 884: return new[]{"建筑"};
            case 821: case 839: case 888: return new[]{"桥梁"};
            case 466: case 547: case 820: return new[]{"列车"};
            case 511: case 751: case 817: return new[]{"汽车"};
            case 970: case 979: case 980: return new[]{"山地"};
            case 975: return new[]{"湖泊"};
            case 976: case 977: case 978: return new[]{"海岸"};
            case 973: return new[]{"海洋"};
            default:return new string[0];
        }
    }
}
