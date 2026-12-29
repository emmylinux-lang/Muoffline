using Client.Main.Objects;
using System.Collections.Generic;

namespace Client.Main.Controllers
{
    public class EffectsController(WorldObject owner)
    {
        public WorldObject Owner { get; } = owner;

        public List<WorldObject> ActiveEffects { get; } = [];

        public void Add(WorldObject effect)
        {
            if (effect == null || ActiveEffects.Contains(effect))
                return;

            ActiveEffects.Add(effect);
        }

        public void Remove(WorldObject effect)
        {
            if (effect == null)
                return;

            ActiveEffects.Remove(effect);
        }

        /// <summary>
        /// Prunes disposed or detached effects so ActiveEffects never leaks references.
        /// </summary>
        public void PruneInactive()
        {
            for (int i = ActiveEffects.Count - 1; i >= 0; i--)
            {
                var effect = ActiveEffects[i];
                if (effect == null || effect.Status == Models.GameControlStatus.Disposed)
                {
                    ActiveEffects.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Detaches and disposes all active effects owned by this object (e.g. on map change or death).
        /// </summary>
        public void ClearAndDispose()
        {
            for (int i = ActiveEffects.Count - 1; i >= 0; i--)
            {
                var effect = ActiveEffects[i];
                ActiveEffects.RemoveAt(i);
                if (effect == null)
                    continue;

                if (effect.World != null)
                    effect.World.RemoveObject(effect);

                if (effect.Status != Models.GameControlStatus.Disposed)
                    effect.Dispose();
            }
        }
    }
}
