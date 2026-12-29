using System;
using System.Linq;
using LearningExperienceEngine.DataModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    public class GrantAccessItemView : MonoBehaviour
    {
        [SerializeField] private Image _iconType;
        [SerializeField] private Sprite _spriteUser;
        [SerializeField] private Sprite _spriteGroup;
        [SerializeField] private TMP_Text _txtGrantee;
        [SerializeField] private TMP_Text _txtPrivileges;
        [SerializeField] private Button _btnDelete;
        [SerializeField] private GameObject _dividerLine;

        public void Initialize(Grant grant, bool canDelete, bool showDivider, Action onDelete)
        {
            if (grant == null) return;

            bool isGroup = string.Equals(grant.GranteeType, "group", StringComparison.OrdinalIgnoreCase);
            if (_iconType != null)
            {
                var sprite = isGroup ? _spriteGroup : _spriteUser;
                if (sprite != null) _iconType.sprite = sprite;
            }

            if (_txtGrantee != null)
            {
                _txtGrantee.text = grant.GranteeId ?? string.Empty;
            }

            if (_txtPrivileges != null)
            {
                var privs = grant.Privileges != null && grant.Privileges.Count > 0
                    ? grant.Privileges.Select(ToDisplayPrivilege)
                    : new[] { "Read" };
                _txtPrivileges.text = string.Join(", ", privs);
            }

            if (_btnDelete != null)
            {
                _btnDelete.gameObject.SetActive(canDelete);
                _btnDelete.onClick.RemoveAllListeners();
                if (canDelete && onDelete != null)
                {
                    _btnDelete.onClick.AddListener(() => onDelete());
                }
            }

            if (_dividerLine != null)
            {
                _dividerLine.SetActive(showDivider);
            }
        }

        private static string ToDisplayPrivilege(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            var s = raw.Trim();
            return char.ToUpperInvariant(s[0]) + (s.Length > 1 ? s.Substring(1).ToLowerInvariant() : string.Empty);
        }
    }
}
