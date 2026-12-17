using Game.GamePlay;
using UnityEngine;
using UnityEngine.UI;

namespace Game.UI
{
    /// <summary>前台个人喧响。绑定和回填直接定位，只有实际增长追数，动画不回写资源。</summary>
    public sealed class DecibelReadout : UIWidget
    {
        // 录屏中头像高 89，面板中高 64。图集按面板的两倍尺寸切片。
        private const float Scale = .72f;
        private const float Chase = .15f, FeedbackLifetime = 1.2f;
        private static readonly int[] Bearings = { 1, 4, -1, 3, 5, 4, 7, 18, 6, 7 };

        [SerializeField] private Sprite[] _numbers;
        [SerializeField] private Sprite[] _ranks;
        [SerializeField] private Sprite[] _english;
        [SerializeField] private Sprite _chain, _assist, _break, _anomaly;

        private Image _rankPlate, _pointsPlate, _labelPlate, _rank, _points, _label, _times, _count;
        private Image _star, _core, _glow, _cutout;
        private readonly Image[] _digits = new Image[4];
        private DecibelInk[] _inks;
        private int _target, _shown = -1, _tier, _multiplier;
        private float _from, _start, _burst, _expires, _nextFrame;
        private DecibelFeedback _feedback;
        private bool _bound;

        public override void OnInit()
        {
            Image Find(string name) => transform.Find(name).GetComponent<Image>();
            _rankPlate = Find("RankPlate");
            _pointsPlate = Find("PointsPlate");
            _labelPlate = Find("LabelPlate");
            _rank = Find("Rank");
            _points = Find("PTS");
            _label = Find("Label");
            _times = Find("Times");
            _count = Find("Count");
            _star = Find("Star");
            _core = Find("Core");
            _glow = Find("Glow");
            _cutout = Find("Cutout");
            for (int i = 0; i < 4; i++) _digits[i] = Find("Digit" + i);
            _inks = GetComponentsInChildren<DecibelInk>(true);
            ResetBinding();
        }

        public override void OnRecycle() => ResetBinding();

        public void ResetBinding()
        {
            _bound = false;
            ClearEffects();
            gameObject.SetActive(false);
        }

        private void ClearEffects()
        {
            _burst = float.NegativeInfinity;
            _feedback = DecibelFeedback.None;
            _shown = -1;
            _nextFrame = 0;
        }

        private void OnDisable()
        {
            _from = _target;
            ClearEffects();
        }

        private void OnEnable()
        {
            if (_bound) Draw(Time.unscaledTime, true);
        }

        public void SetValue(float value, float maximum, bool snapshot)
        {
            if (maximum <= 0f)
            {
                ResetBinding();
                return;
            }
            int next = Mathf.FloorToInt(Mathf.Clamp(value, 0f, Mathf.Min(maximum, 9999f)));
            int tier = value >= maximum ? 3 : next >= 2000 ? 2 : next >= 1000 ? 1 : 0;
            bool snap = snapshot || !_bound || !isActiveAndEnabled || next < _target;
            if (!snap && next == _target && tier == _tier) return;
            float now = Time.unscaledTime;
            if (snap) ClearEffects();
            else if (tier > _tier) _burst = now;
            _from = snap ? next : Interpolated(now);
            _start = now;
            _target = next;
            _tier = tier;
            // 编辑器预览场景不保证执行 OnEnable，首次绑定也显式绘制。
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            _bound = true;
            if (isActiveAndEnabled) Draw(now, true);
        }

        public void ShowFeedback(DecibelFeedback kind, int count)
        {
            if (!_bound || !isActiveAndEnabled || kind == DecibelFeedback.None) return;
            _feedback = kind;
            _multiplier = Mathf.Clamp(count, 1, 9);
            float now = Time.unscaledTime;
            _expires = now + FeedbackLifetime;
            Draw(now, true);
        }

        private float Interpolated(float now)
        {
            float t = Mathf.Clamp01((now - _start) / Chase);
            return Mathf.Lerp(_from, _target, t * (2f - t));
        }

        private void Update()
        {
            if (!_bound || (_shown == _target && _tier == 0 && _feedback == DecibelFeedback.None)) return;
            float now = Time.unscaledTime;
            if (now < _nextFrame) return;
            Draw(now, false);
        }

        private void Draw(float now, bool refresh)
        {
            _nextFrame = now + 1f / 30f;
            if (_feedback != DecibelFeedback.None && now >= _expires)
            {
                _feedback = DecibelFeedback.None;
                refresh = true;
            }
            int value = Mathf.FloorToInt(Interpolated(now));
            if (_shown != value)
            {
                _shown = value;
                LayoutDigits(value);
            }
            if (refresh) LayoutLabels();
            Paint(now);
        }

        private static void Place(Image image, float x, float y, float width, float height)
        {
            var rect = image.rectTransform;
            rect.anchoredPosition = new Vector2(x, -y) * Scale;
            rect.sizeDelta = new Vector2(width, height) * Scale;
        }

        private void LayoutDigits(int value)
        {
            int pen = 248, divisor = 1000;
            for (int i = 0; i < 4; ++i, divisor /= 10)
            {
                int n = value / divisor % 10;
                Image image = _digits[i];
                image.sprite = _numbers[n];
                int offset = n == 1 && i == 0 ? 11 : Bearings[n];
                Place(image, pen + offset, 13, image.sprite.rect.width / (Scale * 2f), 70);
                pen += n == 1 ? (i == 0 ? 47 : 40) : 65;
            }
            Place(_points, pen + 2, 40, 143, 43);
            Place(_pointsPlate, 235, 0, pen - 70, 96);
        }

        private void LayoutLabels()
        {
            bool ranked = _tier > 0;
            _rankPlate.gameObject.SetActive(ranked);
            _rank.gameObject.SetActive(ranked);
            _glow.gameObject.SetActive(ranked);
            _star.gameObject.SetActive(ranked);
            _core.gameObject.SetActive(ranked);
            _cutout.gameObject.SetActive(ranked);
            if (ranked)
            {
                _rank.sprite = _ranks[_tier - 1];
                Place(_rank, _tier == 2 ? 19 : 13, 12, _rank.sprite.rect.width / (Scale * 2f), 113);
            }
            Sprite text = _feedback switch
            {
                DecibelFeedback.Chain => _chain,
                DecibelFeedback.Assist => _assist,
                DecibelFeedback.Break => _break,
                DecibelFeedback.Anomaly => _anomaly,
                _ => ranked ? _english[_tier - 1] : null
            };
            bool multiple = _feedback == DecibelFeedback.Chain && _multiplier > 1;
            _label.gameObject.SetActive(text != null);
            _labelPlate.gameObject.SetActive(text != null);
            _times.gameObject.SetActive(multiple);
            _count.gameObject.SetActive(multiple);
            if (text == null) return;
            _label.sprite = text;
            float w = text.rect.width / (2f * Scale);
            Place(_label, 228, 96, w, text.rect.height / (2f * Scale));
            if (multiple) _count.sprite = _numbers[_multiplier];
            Place(_labelPlate, 218, 88, multiple ? 160 : w + 41, 50);
        }

        private void Paint(float now)
        {
            float age = now - _burst;
            float pulse = _tier == 0 ? 0f : Mathf.Clamp01(1f - age / (_tier == 3 ? .32f : .18f));
            Color a, b;
            switch (_tier)
            {
                case 1: a = new Color32(0, 255, 188, 255); b = new Color32(0, 173, 255, 255); break;
                case 2: a = new Color32(255, 222, 0, 255); b = new Color32(187, 255, 20, 255); break;
                case 3: a = new Color32(255, 101, 0, 255); b = new Color32(255, 209, 20, 255); break;
                default: a = new Color32(242, 240, 242, 255); b = new Color32(143, 138, 141, 255); break;
            }
            if (_tier == 3 && age < .12f) a = b = new Color32(255, 42, 68, 255);
            // 在同一坐标系采样扫色。每个字只需更新左右端点，低档为上下渐变。
            float sweep = Mathf.Sin(now * 5f) * .42f;
            foreach (var ink in _inks)
            {
                if (!ink.isActiveAndEnabled) continue;
                var rect = (RectTransform)ink.transform;
                float x = rect.anchoredPosition.x / (670f * Scale) + sweep;
                Color left = _tier == 0 ? a : Color.Lerp(a, b, x);
                Color right = _tier == 0 ? b : Color.Lerp(a, b, x + rect.rect.width / (670f * Scale));
                ink.SetGradient(left, right, _tier == 0);
            }

            if (_tier == 0) return;
            float phase = .45f + now * (_tier == 3 ? 1.7f : 1f);
            float glint = Mathf.Pow(Mathf.Sin(phase * Mathf.PI), 6f);
            float size = 38f * glint + (_tier == 3 ? 174f : 60f) * pulse;
            bool high = Mathf.FloorToInt(phase) % 2 == 0;
            float cx = pulse > 0 ? 202 : high ? 545 : 410;
            float cy = pulse > 0 ? 38 : high ? 5 : 92;
            Spark(_glow, cx, cy, size * 1.55f);
            Spark(_star, cx, cy, size);
            Spark(_core, cx, cy, size * .68f);
            Spark(_cutout, 119, 65, Mathf.Max(0, 1f - glint * 2f) * 33f);
        }

        private static void Spark(Image image, float x, float y, float size)
        {
            Place(image, x - size * .5f, y - size * .5f, size, size);
        }
    }
}
