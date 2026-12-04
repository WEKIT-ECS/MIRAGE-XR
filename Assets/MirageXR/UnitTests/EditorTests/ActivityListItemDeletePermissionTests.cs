using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.DTOs;
using NUnit.Framework;
using UnityEngine.Events;

namespace MirageXR.Tests.EditorTests
{
    public class ActivityListItemDeletePermissionTests
    {
        private sealed class StubAuthorizationManager : IAuthorizationManager
        {
            private readonly Func<string, string, bool> _hasPrivilege;

            public StubAuthorizationManager(
                string userSub,
                string userName,
                string fullName,
                Func<string, string, bool> hasPrivilege)
            {
                UserSub = userSub;
                UserName = userName;
                UserFullName = fullName;
                _hasPrivilege = hasPrivilege;
            }

            public event UnityAction OnLogoutCompleted { add { } remove { } }
            public event UnityAction<string> OnLoginCompleted { add { } remove { } }
            public event UnityAction OnPrivilegesChanged { add { } remove { } }

            public bool IsInitialized => true;
            public string AccessToken => string.Empty;
            public string UserSub { get; }
            public string UserName { get; }
            public string UserEmail => string.Empty;
            public string UserFullName { get; }
            public bool CanCreateActivity => false;
            public IReadOnlyList<string> UserGroups => Array.Empty<string>();
            public IReadOnlyList<string> UserPrivileges => Array.Empty<string>();
            public IReadOnlyList<string> AllowedCustomerScopes => Array.Empty<string>();
            public IReadOnlyList<string> CreationCustomerScopes => Array.Empty<string>();
            public IReadOnlyList<string> DuplicationDestinationScopes => Array.Empty<string>();

            public UniTask WaitForInitialization() => UniTask.CompletedTask;
            public UniTask InitializeAsync() => UniTask.CompletedTask;
            public bool LoggedIn() => true;
            public UniTask Login() => UniTask.CompletedTask;
            public void Logout() { }
            public bool HasScopePrivilege(string customerScope, string privilege) =>
                _hasPrivilege != null && _hasPrivilege(customerScope, privilege);
            public List<string> GetScopesWithPrivilege(string privilege) => new List<string>();
        }

        private static IAuthorizationManager CreateAuth(
            string userSub = "user-sub-1",
            string userName = "jdoe",
            string fullName = "Jane Doe",
            Func<string, string, bool> hasPrivilege = null)
        {
            return new StubAuthorizationManager(userSub, userName, fullName, hasPrivilege);
        }

        [Test]
        public void CanCurrentUserDelete_NullActivity_ReturnsFalse()
        {
            var auth = CreateAuth();
            Assert.IsFalse(ActivityListItem_v2.CanCurrentUserDelete(null, auth));
        }

        [Test]
        public void CanCurrentUserDelete_EffectivePermissionsDeleteTrue_ReturnsTrue()
        {
            var auth = CreateAuth();
            var activity = new LearningExperienceEngine.DTOs.Activity
            {
                Owner = "someone-else",
                EffectivePermissions = new EffectivePermissions { Delete = true }
            };

            Assert.IsTrue(ActivityListItem_v2.CanCurrentUserDelete(activity, auth));
        }

        [Test]
        public void CanCurrentUserDelete_EffectivePermissionsDeleteFalse_NonAuthorNoPrivilege_ReturnsFalse()
        {
            var auth = CreateAuth();
            var activity = new LearningExperienceEngine.DTOs.Activity
            {
                Owner = "someone-else",
                CustomerScope = "wekit",
                EffectivePermissions = new EffectivePermissions { Delete = false }
            };

            Assert.IsFalse(ActivityListItem_v2.CanCurrentUserDelete(activity, auth));
        }

        [Test]
        public void CanCurrentUserDelete_EffectivePermissionsDeleteFalse_MatchesCreatorByUserSub_ReturnsTrue()
        {
            var creatorGuid = Guid.NewGuid();
            var auth = CreateAuth(userSub: creatorGuid.ToString());
            var activity = new LearningExperienceEngine.DTOs.Activity
            {
                Creator = new Creator { Id = creatorGuid, Name = "Other Name" },
                EffectivePermissions = new EffectivePermissions { Delete = false }
            };

            Assert.IsTrue(ActivityListItem_v2.CanCurrentUserDelete(activity, auth));
        }

        [Test]
        public void CanCurrentUserDelete_EffectivePermissionsDeleteFalse_MatchesOwnerByUserName_ReturnsTrue()
        {
            var auth = CreateAuth(userSub: "sub-999", userName: "jdoe");
            var activity = new LearningExperienceEngine.DTOs.Activity
            {
                Owner = "jdoe",
                EffectivePermissions = new EffectivePermissions { Delete = false }
            };

            Assert.IsTrue(ActivityListItem_v2.CanCurrentUserDelete(activity, auth));
        }

        [Test]
        public void CanCurrentUserDelete_EffectivePermissionsDeleteFalse_MatchesCreatorByFullName_ReturnsTrue()
        {
            var auth = CreateAuth(userSub: "sub-999", fullName: "Jane Doe");
            var activity = new LearningExperienceEngine.DTOs.Activity
            {
                Creator = new Creator { Id = Guid.NewGuid(), Name = "Jane Doe" },
                EffectivePermissions = new EffectivePermissions { Delete = false }
            };

            Assert.IsTrue(ActivityListItem_v2.CanCurrentUserDelete(activity, auth));
        }

        [Test]
        public void CanCurrentUserDelete_EffectivePermissionsDeleteFalse_HasScopeDeletePrivilege_ReturnsTrue()
        {
            var auth = CreateAuth(hasPrivilege: (scope, priv) => scope == "acme" && priv == "delete");
            var activity = new LearningExperienceEngine.DTOs.Activity
            {
                Owner = "someone-else",
                CustomerScope = "acme",
                EffectivePermissions = new EffectivePermissions { Delete = false }
            };

            Assert.IsTrue(ActivityListItem_v2.CanCurrentUserDelete(activity, auth));
        }

        [Test]
        public void CanCurrentUserDelete_EffectivePermissionsDeleteFalse_HasWildcardAdminPrivilege_ReturnsTrue()
        {
            var auth = CreateAuth(hasPrivilege: (scope, priv) => scope == "*" && priv == "admin");
            var activity = new LearningExperienceEngine.DTOs.Activity
            {
                Owner = "someone-else",
                CustomerScope = "wekit",
                EffectivePermissions = new EffectivePermissions { Delete = false }
            };

            Assert.IsTrue(ActivityListItem_v2.CanCurrentUserDelete(activity, auth));
        }

        [Test]
        public void CanCurrentUserDelete_NullEffectivePermissions_LegacyFallbackReturnsTrue()
        {
            var auth = CreateAuth();
            var activity = new LearningExperienceEngine.DTOs.Activity
            {
                Owner = "legacy-user",
                EffectivePermissions = null
            };

            Assert.IsTrue(ActivityListItem_v2.CanCurrentUserDelete(activity, auth));
        }
    }
}
