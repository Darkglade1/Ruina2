using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using Ruina2.Ruina2Code.Monsters.Act3.BigBird;
using Ruina2.Ruina2Code.Monsters.UninvitedGuests.Argalia;
using Ruina2.Ruina2Code.Powers;

namespace Ruina2.Ruina2Code.Monsters;

public abstract class AbstractAllyMonster : AbstractMultiIntentMonster
{
    public bool IsAlly = true;
    public bool IsTargetableByPlayers = false;
    public bool CanApplyPowersToAllies;
    public bool MassAttackHitsPlayer = false;

    public AbstractAllyMonster()
    {
        ShouldClearBlockAtStartOfOwnTurn = false;
    }
    
    public override async Task AfterAddedToRoom()
    { 
        await base.AfterAddedToRoom();
        SetToSide(CombatSide.Player);
        if (!(this is Roland))
        {
            FlipHorizontal();
        }
        SetUpAllyButton("AllyBlockButton","res://Ruina2/images/ui/ally_block_button.tscn", "res://Ruina2/images/ui/BlockIcon.png", 0);
        CanApplyPowersToAllies = true;
        if (CombatState.Players.Count > 1)
        {
            await PowerCmd.Apply<MultiplayerAlly>(new ThrowingPlayerChoiceContext(), Creature, GetAllyMultiplayerDamageModifier(CombatState), Creature,  null);
        }
    }

    public static int GetAllyMultiplayerDamageModifier(ICombatState combatState)
    {
        return (int)(Creature.ScaleHpForMultiplayer(100, combatState.Encounter, combatState.Players.Count,
            combatState.RunState.CurrentActIndex) - 100);
    }
    
    public override Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && IsAlly)
        {
            CanApplyPowersToAllies = false;
        }
        return Task.CompletedTask;
    }
    
    public override Task AfterSideTurnEndLate(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Enemy && IsAlly)
        {
            Creature.Block = 0;
        }
        return Task.CompletedTask;
    }

    // Needed to prevent random target effects from affecting allies.
    // However this also impacts powers applied to allies.
    public override bool ShouldAllowHitting(Creature creature)
    {
        if (creature.Monster == this)
        {
            if (IsAlly && (IsTargetableByPlayers || CanApplyPowersToAllies))
            {
                return true;
            }
            else if (IsAlly)
            {
                return creature.CombatState?.CurrentSide == CombatSide.Enemy;
            }
        }
        return true;
    }
    
    public override bool TryModifyPowerAmountReceived(
        PowerModel canonicalPower,
        Creature target,
        Decimal amount,
        Creature? applier,
        out Decimal modifiedAmount)
    {
        if (target == Creature && applier != null && applier.IsPlayer)
        {
            if (canonicalPower is ImpaledPower)
            {
                modifiedAmount = amount;
                return false;
            }
            if (IsAlly && !IsTargetableByPlayers)
            {
                modifiedAmount = 0M;
                return true;
            }
        }
        modifiedAmount = amount;
        return false;
    }
    
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (IsAlly && !IsTargetableByPlayers && this is Sage)
        {
            List<PowerModel> impaledPowers = new List<PowerModel>();
            foreach (var power in Creature.Powers)
            {
                if (power is ImpaledPower impaledPower)
                {
                    impaledPowers.Add(impaledPower);
                }
            }
            foreach (var power in impaledPowers)
            {
                if (power is ImpaledPower impaledPower)
                {
                    await impaledPower.DislodgeAllArrows(new ThrowingPlayerChoiceContext(), cardPlay.Card);
                    await PowerCmd.Remove(impaledPower);
                }
            }
            await DisableApplyPowersToAllies();
        }
    }
    
    public override Decimal ModifyHpLostAfterOstyLate(
        Creature target,
        Decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (target == Creature && dealer != null && dealer.IsPlayer)
        {
            if (IsAlly && !IsTargetableByPlayers)
            {
                return 0;
            }
        }
        return amount;
    }
    
    protected NAllyButton? SetUpAllyButton(string buttonName, string scene, string path, int positionIndex)
    {
        NCreature? creatureNode = NCombatRoom.Instance?.GetCreatureNode(Creature);
        Marker2D? specialNode = creatureNode?.GetSpecialNode<Marker2D>("%IntentPos");
        if (specialNode != null)
        {
            var buttonScene = GD.Load<PackedScene>(scene);
            if (buttonScene != null)
            {
                var button = buttonScene.Instantiate<NAllyButton>();
                if (button != null)
                {
                    button.Name = buttonName;
                    TextureRect? textureNode = button.GetNodeOrNull<TextureRect>("%ButtonVisual");
                    if (textureNode != null)
                    {
                        textureNode.Texture = GD.Load<Texture2D>(path);
                    }
                    button.owner = this;
                    specialNode.AddChildSafely(button);
                    button.Position += new Vector2(-125f, 50f - (75f * positionIndex));
                    return button;
                }
            }
        }
        return null;
    }
    
    protected void RemoveAllyBlockButton()
    {
        NCreature? creatureNode = NCombatRoom.Instance?.GetCreatureNode(Creature);
        Marker2D? specialNode = creatureNode?.GetSpecialNode<Marker2D>("%IntentPos");
        if (specialNode != null)
        {
            var allyBlockButton = specialNode.GetNodeOrNull<NAllyButton>("AllyBlockButton");
            if (allyBlockButton != null)
            {
                specialNode.RemoveChildSafely(allyBlockButton);
                allyBlockButton.QueueFree();
            }
        }
    }
    
    public async Task AllowApplyPowersToAllies()
    {
        CanApplyPowersToAllies = true;
    }
    
    public async Task DisableApplyPowersToAllies()
    {
        CanApplyPowersToAllies = false;
    }

    public async Task AllyBlock(decimal amount)
    {
        await CreatureCmd.GainBlock(Creature, Creature.ScaleHpForMultiplayer(amount, CombatState.Encounter, CombatState.Players.Count, CombatState.RunState.CurrentActIndex), ValueProp.Unpowered, null);
    }
    
    public virtual async Task OnBossDeath(int phase)
    {
        SetToSide(CombatSide.Enemy);
        if (phase > -1)
        {
            await ResetIdle(0.5f, phase);
        }
        else
        {
            await ResetIdle(0.5f);
        }
        BattleEndTalk();
        await WaitAnimation(2.0f);
        SetToSide(CombatSide.Player);
    }
    
    public virtual async Task OnBossDeath()
    {
        await OnBossDeath(-1);
    }

    protected virtual void BattleEndTalk()
    {
    }
}