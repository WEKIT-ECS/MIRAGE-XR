using UnityEngine;

namespace MirageXR
{
    public class ActivitySharePopupSpatialView : ActivitySharePopupView
    {
        protected override void EnsureUiBuilt()
        {
            base.EnsureUiBuilt();
            transform.localScale = Vector3.one;
        }
    }
}
