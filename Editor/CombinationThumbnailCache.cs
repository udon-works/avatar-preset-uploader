using System;
using System.Collections.Generic;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    internal sealed class CombinationThumbnailCache : IDisposable
    {
        private readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();
        internal int Count { get { return cache.Count; } }

        internal Texture2D Get(string id)
        {
            Texture2D texture;
            if (cache.TryGetValue(id, out texture)) return texture;
            texture = new Texture2D(148, 68, TextureFormat.RGBA32, false)
            { hideFlags = HideFlags.HideAndDontSave, name = "Combination thumbnail DEMO" };
            int hash = unchecked((int)2166136261u);
            unchecked { foreach (char value in id) hash = (hash ^ value) * 16777619; }
            var color = new Color(.2f + ((hash >> 1) & 255) / 1000f, .23f + ((hash >> 9) & 255) / 1100f, .36f + ((hash >> 17) & 255) / 1200f, 1);
            var pixels = new Color[148 * 68];
            for (int y = 0; y < 68; y++)
                for (int x = 0; x < 148; x++) pixels[y * 148 + x] = color * (.72f + .28f * y / 68f);
            texture.SetPixels(pixels);
            texture.Apply();
            cache.Add(id, texture);
            return texture;
        }

        public void Dispose()
        {
            foreach (var texture in cache.Values) if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
            cache.Clear();
        }
    }
}
