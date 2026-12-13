using UnityEngine;
using UnityEngine.UI;

namespace Senze.Mulo.Client
{
    internal sealed class MuloMenuWeather : MonoBehaviour
    {
        private Texture2D _fogTexture;
        private RawImage[] _fog;

        internal void Initialize()
        {
            _fogTexture = CreateFogTexture();
            _fog = new RawImage[2];
            for (var i = 0; i < _fog.Length; i++)
            {
                var layer = new GameObject("Mulo drifting fog", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                var rect = (RectTransform)layer.transform;
                rect.SetParent(transform, false);
                rect.anchorMin = new Vector2(0f, i == 0 ? 0.16f : 0.32f);
                rect.anchorMax = new Vector2(1f, i == 0 ? 0.61f : 0.77f);
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                _fog[i] = layer.GetComponent<RawImage>();
                _fog[i].raycastTarget = false;
                _fog[i].texture = _fogTexture;
                _fog[i].color = new Color(0.36f, 0.46f, 0.53f, i == 0 ? 0.18f : 0.11f);
            }
            var rain = new GameObject("Mulo falling rain", typeof(RectTransform), typeof(CanvasRenderer), typeof(MuloMenuRain));
            var rainRect = (RectTransform)rain.transform;
            rainRect.SetParent(transform, false);
            rainRect.anchorMin = Vector2.zero;
            rainRect.anchorMax = Vector2.one;
            rainRect.offsetMin = Vector2.zero;
            rainRect.offsetMax = Vector2.zero;
            rain.GetComponent<MuloMenuRain>().raycastTarget = false;
        }

        private void Update()
        {
            if (_fog == null) return;
            var time = Time.unscaledTime;
            _fog[0].uvRect = new Rect(Mathf.Repeat(time * 0.007f, 1f), 0f, 1f, 1f);
            _fog[1].uvRect = new Rect(Mathf.Repeat(0.43f - time * 0.004f, 1f), 0f, 1.4f, 1f);
        }

        private static Texture2D CreateFogTexture()
        {
            const int width = 256;
            const int height = 128;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.name = "Mulo menu fog";
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            var pixels = new Color32[width * height];
            for (var y = 0; y < height; y++)
            {
                var v = (float)y / (height - 1);
                var edge = Mathf.Sin(v * Mathf.PI);
                edge *= edge;
                for (var x = 0; x < width; x++)
                {
                    var u = (float)x / (width - 1);
                    // Blend matching noise edges so horizontal scrolling has no seam.
                    var broad = Mathf.Lerp(Mathf.PerlinNoise(7f + u * 4f, 11f + v * 3f),
                        Mathf.PerlinNoise(7f + (u - 1f) * 4f, 11f + v * 3f), Mathf.SmoothStep(0f, 1f, u));
                    var detail = Mathf.Lerp(Mathf.PerlinNoise(19f + u * 12f, 5f + v * 7f),
                        Mathf.PerlinNoise(19f + (u - 1f) * 12f, 5f + v * 7f), Mathf.SmoothStep(0f, 1f, u));
                    var alpha = Mathf.Clamp01((broad * 0.8f + detail * 0.2f - 0.25f) * 1.8f) * edge;
                    pixels[y * width + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void OnDestroy()
        {
            if (_fogTexture != null) Destroy(_fogTexture);
        }
    }

    internal sealed class MuloMenuRain : MaskableGraphic
    {
        private readonly Vector4[] _drops = CreateDrops();

        private static Vector4[] CreateDrops()
        {
            var random = new System.Random(947322);
            var drops = new Vector4[210];
            for (var i = 0; i < drops.Length; i++)
                drops[i] = new Vector4((float)random.NextDouble(), (float)random.NextDouble(),
                    (float)random.NextDouble(), (float)random.NextDouble());
            return drops;
        }

        private void Update() { SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var area = rectTransform.rect;
            if (area.width <= 0f || area.height <= 0f) return;
            var scale = area.height / 1440f;
            var time = Time.unscaledTime;
            foreach (var drop in _drops)
            {
                var speed = 0.45f + drop.z * 0.65f;
                var y = Mathf.Repeat(drop.y - time * speed, 1.12f) - 0.06f;
                var x = Mathf.Repeat(drop.x - time * speed * 0.07f, 1f);
                var head = new Vector2(area.xMin + x * area.width, area.yMin + y * area.height);
                var length = (14f + drop.z * 29f) * scale;
                var tail = head + new Vector2(length * 0.13f, length);
                var halfWidth = (0.35f + drop.z * 0.4f) * scale;
                var alpha = (0.035f + drop.w * 0.10f) * color.a;
                var tipColor = new Color(0.58f, 0.72f, 0.83f, alpha);
                var tailColor = new Color(0.58f, 0.72f, 0.83f, 0f);
                var start = mesh.currentVertCount;
                mesh.AddVert(new Vector3(head.x - halfWidth, head.y), tipColor, Vector4.zero);
                mesh.AddVert(new Vector3(head.x + halfWidth, head.y), tipColor, Vector4.zero);
                mesh.AddVert(new Vector3(tail.x + halfWidth, tail.y), tailColor, Vector4.zero);
                mesh.AddVert(new Vector3(tail.x - halfWidth, tail.y), tailColor, Vector4.zero);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start + 2, start + 3, start);
            }
        }
    }
}
