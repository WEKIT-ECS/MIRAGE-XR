using System;
using UnityEngine;

namespace MirageXR
{
    public class ActivitySharePopupSpatialView : ActivitySharePopupView
    {
        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            base.Initialization(onClose, args);
            transform.localScale = Vector3.one;
        }
    }
}
