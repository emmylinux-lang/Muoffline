#nullable enable
using Client.Main.Core.Utilities;
using Client.Main.Objects.Effects.RageFighter;
using Client.Main.Objects.Effects.Summoner;

namespace Client.Main.Objects.Effects.Skills
{
    /// <summary>
    /// Registers ported Summoner and Rage Fighter visual effect classes with SkillVisualEffectRegistry
    /// so offline skill casts display their authentic animations and effects.
    /// </summary>
    [SkillVisualEffect(214)] // Drain Life
    public sealed class DrainLifeSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
        {
            if (context.Caster == null || context.World == null)
                return null;

            WalkerObject target = context.Caster;
            if (context.TargetId != 0 && context.World.TryGetWalkerById(context.TargetId, out var found) && found != null)
                target = found;
            return new DrainLifeEffect(context.Caster, target);
        }
    }

    [SkillVisualEffect(215)] // Chain Lightning
    public sealed class ChainLightningSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
            => context.Caster == null ? null : new ChainLightningCastEffect(context.Caster);
    }

    [SkillVisualEffect(217)] // Damage Reflection (Thorns)
    public sealed class DamageReflectionSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
        {
            if (context.Caster == null)
                return null;
            WalkerObject? target = context.Caster;
            if (context.TargetId != 0 && context.World != null && context.World.TryGetWalkerById(context.TargetId, out var found) && found != null)
                target = found;
            return new AliceBuffEffect(context.Caster, target, AliceBuffEffect.Kind.Thorns);
        }
    }

    [SkillVisualEffect(218)] // Berserker
    public sealed class BerserkerSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
            => context.Caster == null ? null : new AliceBuffEffect(context.Caster, context.Caster, AliceBuffEffect.Kind.Berserker);
    }

    [SkillVisualEffect(219)] // Sleep
    public sealed class SleepSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
        {
            if (context.Caster == null)
                return null;
            WalkerObject? target = context.Caster;
            if (context.TargetId != 0 && context.World != null && context.World.TryGetWalkerById(context.TargetId, out var found) && found != null)
                target = found;
            return new AliceBuffEffect(context.Caster, target, AliceBuffEffect.Kind.Sleep);
        }
    }

    [SkillVisualEffect(220)] // Blind
    public sealed class BlindSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
        {
            if (context.Caster == null)
                return null;
            WalkerObject? target = context.Caster;
            if (context.TargetId != 0 && context.World != null && context.World.TryGetWalkerById(context.TargetId, out var found) && found != null)
                target = found;
            return new AliceBuffEffect(context.Caster, target, AliceBuffEffect.Kind.Blind);
        }
    }

    [SkillVisualEffect(230)] // Lightning Shock
    public sealed class LightningShockSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
            => context.Caster == null ? null : new LightningShockEffect(context.Caster);
    }

    [SkillVisualEffect(260)] // Killing Blow
    public sealed class KillingBlowSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
            => context.Caster == null ? null : new KillingBlowEffect(context.Caster, context.TargetId);
    }

    [SkillVisualEffect(261)] // Beast Uppercut
    public sealed class BeastUppercutSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
            => context.Caster == null ? null : new BeastUppercutEffect(context.Caster, context.TargetId);
    }

    [SkillVisualEffect(262)] // Chain Drive
    public sealed class ChainDriveSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
            => context.Caster == null ? null : new ChainDriveEffect(context.Caster, context.TargetId);
    }

    [SkillVisualEffect(263)] // Dark Side
    public sealed class DarkSideSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
            => context.Caster == null ? null : new DarkSideEffect(context.Caster, context.TargetId);
    }

    [SkillVisualEffect(264)] // Dragon Roar
    public sealed class DragonRoarSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
            => context.Caster == null ? null : new DragonRoarEffect(context.Caster, context.TargetPosition);
    }

    [SkillVisualEffect(265)] // Dragon Slasher
    public sealed class DragonSlasherSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
            => context.Caster == null ? null : new DragonSlasherEffect(context.Caster, context.TargetId);
    }

    [SkillVisualEffect(266)] // Ignore Defense
    [SkillVisualEffect(267)] // Increase Health
    [SkillVisualEffect(268)] // Increase Block
    public sealed class RageBuffSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
            => context.Caster == null ? null : new RageBuffEffect(context.Caster, context.SkillId);
    }

    [SkillVisualEffect(270)] // Phoenix Shot
    public sealed class PhoenixShotSkillEffect : ISkillVisualEffect
    {
        public WorldObject? CreateEffect(SkillEffectContext context)
        {
            if (context.Caster == null)
                return null;

            WalkerObject? target = null;
            if (context.TargetId != 0 && context.World != null)
                context.World.TryGetWalkerById(context.TargetId, out target);

            var fallback = context.TargetPosition ?? (context.Caster.Position + context.Caster.WorldPosition.Forward * 300f);
            return new PhoenixShotEffect(context.Caster, target, fallback);
        }
    }
}
