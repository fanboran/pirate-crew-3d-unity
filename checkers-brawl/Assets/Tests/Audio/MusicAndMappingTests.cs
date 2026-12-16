using System;
using NUnit.Framework;
using CheckersBrawl.Audio;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;

namespace CheckersBrawl.Tests.Audio
{
    /// <summary>战斗事件、结果乐句与播放距离的纯逻辑验证。</summary>
    public class MusicAndMappingTests
    {

        [Test]
        public void Mapper_EveryWeaponMapsToARegisteredSfx()
        {
            foreach (WeaponId weapon in Enum.GetValues(typeof(WeaponId)))
            {
                SfxId id = AudioEventMapper.SfxForDetonation(weapon);
                Assert.That(SfxCatalog.Get(id).DurationSeconds, Is.GreaterThan(0d),
                    weapon + " 映射到了未登记的 SfxId");
            }
        }

        [Test]
        public void Mapper_WeaponSpecificMappings()
        {
            Assert.That(AudioEventMapper.SfxForDetonation(WeaponId.WoodenCrate), Is.EqualTo(SfxId.WoodCrack));
            Assert.That(AudioEventMapper.SfxForDetonation(WeaponId.GunpowderBarrel), Is.EqualTo(SfxId.WoodCrack));
            Assert.That(AudioEventMapper.SfxForDetonation(WeaponId.Banana), Is.EqualTo(SfxId.Bounce));
            Assert.That(AudioEventMapper.SfxForDetonation(WeaponId.PiecesOfEight), Is.EqualTo(SfxId.Bounce));
            Assert.That(AudioEventMapper.SfxForDetonation(WeaponId.Seagull), Is.EqualTo(SfxId.WaterSplash));
            Assert.That(AudioEventMapper.SfxForDetonation(WeaponId.TidalWave), Is.EqualTo(SfxId.WaterSplash));
            Assert.That(AudioEventMapper.SfxForDetonation(WeaponId.Anchor), Is.EqualTo(SfxId.FleshHit));
            Assert.That(AudioEventMapper.SfxForDetonation(WeaponId.Cannonball), Is.EqualTo(SfxId.Explosion));
            Assert.That(AudioEventMapper.SfxForDetonation(WeaponId.Cannon), Is.EqualTo(SfxId.Explosion));
        }

        [Test]
        public void Mapper_OutcomeToMusicCue()
        {
            // 新口径：返回值 = 是否放乐句，out = 乐句（与 BattleHud.SettlementJingleFor 同一契约）。
            Assert.That(AudioEventMapper.MusicForMatchOutcome(MatchOutcome.Team0Win, true, out SfxId victory),
                Is.True);
            Assert.That(victory, Is.EqualTo(SfxId.VictoryJingle));

            Assert.That(AudioEventMapper.MusicForMatchOutcome(MatchOutcome.LevelFailed, true, out SfxId failed),
                Is.True);
            Assert.That(failed, Is.EqualTo(SfxId.DefeatJingle));

            Assert.That(AudioEventMapper.MusicForMatchOutcome(MatchOutcome.Draw, true, out SfxId draw),
                Is.True);
            Assert.That(draw, Is.EqualTo(SfxId.DefeatJingle));

            Assert.That(AudioEventMapper.MusicForMatchOutcome(MatchOutcome.Team1Win, true, out SfxId aiWin),
                Is.True, "1P 模式 AI 胜 = 玩家失败");
            Assert.That(aiWin, Is.EqualTo(SfxId.DefeatJingle));

            Assert.That(AudioEventMapper.MusicForMatchOutcome(MatchOutcome.Team1Win, false, out _),
                Is.False, "2P 热座蓝队获胜时不应误放胜利/失败乐句");
        }

        [Test]
        public void Mapper_SeagullVariantSelectsAllThree()
        {
            Assert.That(AudioEventMapper.SeagullVariantForRoll(0f), Is.EqualTo(SfxId.SeagullCry1));
            Assert.That(AudioEventMapper.SeagullVariantForRoll(0.33f), Is.EqualTo(SfxId.SeagullCry1));
            Assert.That(AudioEventMapper.SeagullVariantForRoll(0.34f), Is.EqualTo(SfxId.SeagullCry2));
            Assert.That(AudioEventMapper.SeagullVariantForRoll(0.66f), Is.EqualTo(SfxId.SeagullCry2));
            Assert.That(AudioEventMapper.SeagullVariantForRoll(0.67f), Is.EqualTo(SfxId.SeagullCry3));
            Assert.That(AudioEventMapper.SeagullVariantForRoll(1f), Is.EqualTo(SfxId.SeagullCry3));
            Assert.That(AudioEventMapper.SeagullVariantForRoll(-5f), Is.EqualTo(SfxId.SeagullCry1));
        }

        [Test]
        public void Mapper_WithinAudibleRange_UsesRecipeMaxDistance()
        {
            Assert.That(AudioEventMapper.WithinAudibleRange(WeaponId.Cannonball, 10f), Is.True);
            Assert.That(AudioEventMapper.WithinAudibleRange(WeaponId.Cannonball, 5000f), Is.False);
        }

    }
}
