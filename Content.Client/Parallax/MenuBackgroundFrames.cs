// #Cythisiax Added - streams the Fallout 14 animated menu background one frame at a time.
// The old code loaded every 1080p frame of a clip at once on the main thread (about 1.3 GB of
// video memory per clip, 2.6 GB once both had played). Weaker PCs froze on the loading screen
// at the last step (GitHub issue #6). Now a worker thread decodes only the next frame and the
// main thread keeps a single texture, freeing the old one each time.
using System.IO;
using System.Threading.Tasks;
using Robust.Client.Graphics;
using Robust.Shared.ContentPack;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client.Parallax;

/// <summary>
///     Shared player for the menu background clips, used by every <see cref="ParallaxControl"/>.
///     Only one decoded frame is held on the GPU at a time.
/// </summary>
public sealed class MenuBackgroundFrames
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IResourceManager _res = default!;
    [Dependency] private readonly IClyde _clyde = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly ILogManager _logManager = default!;

    private const float FramesPerSecond = 10f;
    // Each clip plays through this many times before it swaps to the other one.
    private const int LoopsPerTheme = 2;

    private static readonly (string Dir, int Count)[] Themes =
    {
        ("/Textures/Parallaxes/brotherhood/", 156),
        ("/Textures/Parallaxes/vetranger/", 163),
    };

    // Lowered if a frame turns out to be missing, so the clip loops before the gap.
    private readonly int[] _counts = new int[Themes.Length];

    private bool _started;
    private int _theme;
    private double _cycleStart;

    private OwnedTexture? _current;
    private (int Theme, int Frame) _currentKey = (-1, -1);

    private Task<Image<Rgba32>?>? _pending;
    private (int Theme, int Frame) _pendingKey;

    private ISawmill _sawmill = default!;

    /// <summary>
    ///     The frame to draw now, or null while the first frame is still decoding or if no clip can be read.
    /// </summary>
    public Texture? GetFrame()
    {
        if (!_started)
            Start();

        CollectPending();

        if (!TryGetWanted(out var wanted))
            return _current;

        if (_pending == null && wanted != _currentKey)
            BeginDecode(wanted);

        return _current;
    }

    private void Start()
    {
        _started = true;
        _sawmill = _logManager.GetSawmill("menu.background");
        for (var i = 0; i < Themes.Length; i++)
            _counts[i] = Themes[i].Count;

        _theme = _random.Next(0, Themes.Length);
        _cycleStart = _timing.RealTime.TotalSeconds;
    }

    // Works out which theme and frame should be on screen right now.
    private bool TryGetWanted(out (int Theme, int Frame) wanted)
    {
        wanted = default;

        // Skip clips with no readable frames; give up if none have any.
        for (var tries = 0; _counts[_theme] == 0; tries++)
        {
            if (tries >= Themes.Length)
                return false;

            _theme = (_theme + 1) % Themes.Length;
            _cycleStart = _timing.RealTime.TotalSeconds;
        }

        var now = _timing.RealTime.TotalSeconds;
        var frameNumber = (int) ((now - _cycleStart) * FramesPerSecond);

        if (frameNumber >= _counts[_theme] * LoopsPerTheme)
        {
            _theme = (_theme + 1) % Themes.Length;
            _cycleStart = now;
            frameNumber = 0;

            if (_counts[_theme] == 0)
                return TryGetWanted(out wanted);
        }

        wanted = (_theme, frameNumber % _counts[_theme]);
        return true;
    }

    private void BeginDecode((int Theme, int Frame) key)
    {
        var path = $"{Themes[key.Theme].Dir}{key.Frame:D4}.jpg";
        var res = _res;
        _pendingKey = key;
        // Decoding a 1080p JPG takes a while on slow CPUs, so it runs off the main thread.
        _pending = Task.Run(() =>
        {
            if (!res.TryContentFileRead(path, out var stream))
                return null;

            using (stream)
            {
                return Image.Load<Rgba32>(stream);
            }
        });
    }

    // Uploads a finished decode (GPU work has to happen on the main thread) and frees the old frame.
    private void CollectPending()
    {
        if (_pending is not { IsCompleted: true } task)
            return;

        _pending = null;
        var key = _pendingKey;

        Image<Rgba32>? image = null;
        if (task.IsCompletedSuccessfully)
        {
            // Safe: the task has already finished, so this never blocks.
#pragma warning disable RA0004
            image = task.Result;
#pragma warning restore RA0004
        }
        else
            _sawmill.Warning($"Failed to decode menu background frame {key.Frame} of clip {key.Theme}: {task.Exception?.GetBaseException().Message}");

        if (image == null)
        {
            // Missing or broken frame: end the clip just before it.
            _counts[key.Theme] = Math.Min(_counts[key.Theme], key.Frame);
            return;
        }

        using (image)
        {
            var texture = _clyde.LoadTextureFromImage(image, "menu-background");
            _current?.Dispose();
            _current = texture;
            _currentKey = key;
        }
    }
}
