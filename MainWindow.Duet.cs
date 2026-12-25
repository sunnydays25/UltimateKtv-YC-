using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UltimateKtv.Playback;

namespace UltimateKtv
{
    public enum DuetRoleSelection
    {
        AllAccompaniment,
        SingMale,
        SingFemale
    }

    public partial class MainWindow
    {
        private sealed class DuetSegmentInfo
        {
            public double StartMs { get; init; }
            public double EndMs { get; init; }
            public string Role { get; init; } = string.Empty;
        }

        private readonly List<DuetSegmentInfo> _duetSegments = new();
        private DuetRoleSelection _duetRole = DuetRoleSelection.AllAccompaniment;
        private string _duetRoleALabel = "男聲";
        private string _duetRoleBLabel = "女聲";
        private bool? _lastDuetAppliedVocal;
        private bool _duetInitialized;

        public bool IsCurrentSongDuet => _duetSegments.Count > 0;
        public string CurrentDuetRoleALabel => _duetRoleALabel;
        public string CurrentDuetRoleBLabel => _duetRoleBLabel;
        public string CurrentDuetSelectionKey => _duetRole switch
        {
            DuetRoleSelection.SingMale => "male",
            DuetRoleSelection.SingFemale => "female",
            _ => "all"
        };

        public void SetDuetRoleFromRemote(string roleKey)
        {
            string normalized = (roleKey ?? string.Empty).Trim().ToLowerInvariant();
            DuetRoleSelection role = normalized switch
            {
                "male" => DuetRoleSelection.SingMale,
                "female" => DuetRoleSelection.SingFemale,
                _ => DuetRoleSelection.AllAccompaniment
            };
            _duetRole = role;
            OnDuetRoleSelected(role);
            _videoDisplayWindow?.HideDuetRoleSelector();
        }

        private void InitializeDuetAutoSwitch()
        {
            if (_duetInitialized) return;
            _duetInitialized = true;

            if (_videoDisplayWindow != null)
            {
                _videoDisplayWindow.DuetRoleSelected -= OnDuetRoleSelected;
                _videoDisplayWindow.DuetRoleSelected += OnDuetRoleSelected;
            }
        }

        private void EnsureDuetEventHooked()
        {
            if (_videoDisplayWindow != null)
            {
                _videoDisplayWindow.DuetRoleSelected -= OnDuetRoleSelected;
                _videoDisplayWindow.DuetRoleSelected += OnDuetRoleSelected;
            }
        }

        private void OnDuetRoleSelected(DuetRoleSelection role)
        {
            _duetRole = role;
            _lastDuetAppliedVocal = null;

            string label = role switch
            {
                DuetRoleSelection.SingMale => $"我唱{_duetRoleALabel}（{_duetRoleBLabel}自動切原唱）",
                DuetRoleSelection.SingFemale => $"我唱{_duetRoleBLabel}（{_duetRoleALabel}自動切原唱）",
                _ => "全部伴唱"
            };
            AppLogger.Log($"[Duet] Role selected: {label}");

            if (role == DuetRoleSelection.AllAccompaniment)
            {
                if (_vocal.Mode != VocalMode.Music)
                {
                    SwitchToMusic();
                }
            }
            else
            {
                UpdateDuetAutoSwitch(System.Threading.Volatile.Read(ref _lastPlaybackTimeMs));
            }
        }

        private void StartDuetForSong(string? filePath)
        {
            _duetSegments.Clear();
            _duetRole = DuetRoleSelection.AllAccompaniment;
            _duetRoleALabel = "男聲";
            _duetRoleBLabel = "女聲";
            _lastDuetAppliedVocal = null;

            EnsureDuetEventHooked();
            _videoDisplayWindow?.HideDuetRoleSelector();

            if (string.IsNullOrWhiteSpace(filePath)) return;

            TryLoadDuetSegmentsAndShowBar(filePath);
        }

        private void TryReloadDuetSegmentsIfMissing(string? filePath)
        {
            if (_duetSegments.Count > 0 || string.IsNullOrWhiteSpace(filePath)) return;
            EnsureDuetEventHooked();
            TryLoadDuetSegmentsAndShowBar(filePath);
        }

        private void TryLoadDuetSegmentsAndShowBar(string filePath)
        {
            string? metaPath = ResolveAiMetadataPath(filePath);
            if (metaPath == null) return;

            var (loaded, roleALabel, roleBLabel) = ReadDuetDataFromAiJson(metaPath);
            if (loaded.Count == 0) return;

            bool hasMale = loaded.Any(s => string.Equals(s.Role, "male", StringComparison.OrdinalIgnoreCase));
            bool hasFemale = loaded.Any(s => string.Equals(s.Role, "female", StringComparison.OrdinalIgnoreCase));
            if (!hasMale || !hasFemale) return;

            _duetSegments.Clear();
            _duetSegments.AddRange(loaded);
            _duetRole = DuetRoleSelection.AllAccompaniment;
            _duetRoleALabel = roleALabel;
            _duetRoleBLabel = roleBLabel;
            _lastDuetAppliedVocal = null;

            AppLogger.Log($"[Duet] Loaded {_duetSegments.Count} duet segments ({_duetRoleALabel}/{_duetRoleBLabel}) from '{metaPath}'");
            _videoDisplayWindow?.ShowDuetRoleSelector(DuetRoleSelection.AllAccompaniment, autoDismissMs: 8000, roleALabel: _duetRoleALabel, roleBLabel: _duetRoleBLabel);
        }

        private void UpdateDuetAutoSwitch(double currentPositionMs)
        {
            if (_duetRole == DuetRoleSelection.AllAccompaniment || _duetSegments.Count == 0) return;
            if (!IsSongPlaybackActive) return;

            DuetSegmentInfo? active = null;
            for (int i = 0; i < _duetSegments.Count; i++)
            {
                var seg = _duetSegments[i];
                if (currentPositionMs >= seg.StartMs && currentPositionMs < seg.EndMs)
                {
                    active = seg;
                    break;
                }
            }

            if (active == null) return;

            bool wantOriginalVocal;
            if (string.Equals(active.Role, "duet", StringComparison.OrdinalIgnoreCase))
            {
                wantOriginalVocal = false;
            }
            else if (_duetRole == DuetRoleSelection.SingMale)
            {
                wantOriginalVocal = string.Equals(active.Role, "female", StringComparison.OrdinalIgnoreCase);
            }
            else if (_duetRole == DuetRoleSelection.SingFemale)
            {
                wantOriginalVocal = string.Equals(active.Role, "male", StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                wantOriginalVocal = false;
            }

            if (_lastDuetAppliedVocal == wantOriginalVocal) return;
            _lastDuetAppliedVocal = wantOriginalVocal;

            if (wantOriginalVocal)
            {
                if (_vocal.Mode != VocalMode.Vocal)
                {
                    SwitchToVocal();
                }
            }
            else
            {
                if (_vocal.Mode != VocalMode.Music)
                {
                    SwitchToMusic();
                }
            }
        }

        private void StopDuetForSong()
        {
            _duetSegments.Clear();
            _duetRole = DuetRoleSelection.AllAccompaniment;
            _duetRoleALabel = "男聲";
            _duetRoleBLabel = "女聲";
            _lastDuetAppliedVocal = null;
            _videoDisplayWindow?.HideDuetRoleSelector();
        }

        private static string? ResolveAiMetadataPath(string videoPath)
        {
            string appended = videoPath + ".ai.json";
            if (File.Exists(appended)) return appended;

            string changed = Path.ChangeExtension(videoPath, ".ai.json");
            if (File.Exists(changed)) return changed;

            return null;
        }

        private static (List<DuetSegmentInfo> Segments, string RoleALabel, string RoleBLabel) ReadDuetDataFromAiJson(string metaPath)
        {
            var result = new List<DuetSegmentInfo>();
            string roleALabel = "男聲";
            string roleBLabel = "女聲";
            try
            {
                string json = File.ReadAllText(metaPath);
                if (string.IsNullOrWhiteSpace(json)) return (result, roleALabel, roleBLabel);

                var root = JObject.Parse(json);

                string? rawA = root.GetValue("DuetRoleALabel", StringComparison.OrdinalIgnoreCase)?.Value<string>();
                if (!string.IsNullOrWhiteSpace(rawA)) roleALabel = rawA.Trim();

                string? rawB = root.GetValue("DuetRoleBLabel", StringComparison.OrdinalIgnoreCase)?.Value<string>();
                if (!string.IsNullOrWhiteSpace(rawB)) roleBLabel = rawB.Trim();

                var token = root.GetValue("DuetSegments", StringComparison.OrdinalIgnoreCase);
                if (token is not JArray arr) return (result, roleALabel, roleBLabel);

                foreach (var item in arr)
                {
                    if (item is not JObject obj) continue;

                    double startMs = obj.GetValue("StartMs", StringComparison.OrdinalIgnoreCase)?.Value<double>() ?? -1;
                    double endMs = obj.GetValue("EndMs", StringComparison.OrdinalIgnoreCase)?.Value<double>() ?? -1;
                    string role = (obj.GetValue("Role", StringComparison.OrdinalIgnoreCase)?.Value<string>() ?? string.Empty).Trim().ToLowerInvariant();

                    if (startMs >= 0 && endMs > startMs && (role == "male" || role == "female" || role == "duet"))
                    {
                        result.Add(new DuetSegmentInfo
                        {
                            StartMs = startMs,
                            EndMs = endMs,
                            Role = role
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"[Duet] Failed to read DuetSegments from '{metaPath}'", ex);
            }
            return (result, roleALabel, roleBLabel);
        }
    }
}
