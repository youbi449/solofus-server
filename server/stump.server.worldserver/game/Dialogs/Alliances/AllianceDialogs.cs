using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Alliances;
using Stump.Server.WorldServer.Handlers.Dialogs;

namespace Stump.Server.WorldServer.Game.Dialogs.Alliances
{
    /// <summary>Fenêtre de création d'alliance : AllianceCreationStarted ouvre le formulaire, AllianceCreationValid le valide.</summary>
    public class AllianceCreationPanel : IDialog
    {
        public AllianceCreationPanel(Character character)
        {
            Character = character;
        }

        public Character Character { get; }

        public DialogTypeEnum DialogType => DialogTypeEnum.DIALOG_ALLIANCE_CREATE;

        public void Open()
        {
            if (Character.AllianceMember != null)
            {
                Character.Client.Send(new AllianceCreationResultMessage(AllianceResult.AlreadyInGroup));
                return;
            }

            if (Character.GuildMember == null || !Character.GuildMember.IsBoss)
            {
                Character.Client.Send(new AllianceCreationResultMessage(AllianceResult.RequirementUnmet));
                return;
            }

            Character.SetDialog(this);
            Character.Client.Send(new AllianceCreationStartedMessage());
        }

        public void Close()
        {
            Character.CloseDialog(this);
            DialogHandler.SendLeaveDialogMessage(Character.Client, DialogType);
        }

        public void Create(string name, string tag, SocialEmblem emblem)
        {
            var result = AllianceManager.Instance.CreateAlliance(Character, name, tag, emblem);
            Character.Client.Send(new AllianceCreationResultMessage(result));

            if (result == AllianceResult.Ok)
                Close();
        }
    }

    /// <summary>Fenêtre de modification du nom, du tag et de l'emblème (réservée au général d'alliance).</summary>
    public class AllianceModificationPanel : IDialog
    {
        public AllianceModificationPanel(Character character)
        {
            Character = character;
        }

        public Character Character { get; }

        public DialogTypeEnum DialogType => DialogTypeEnum.DIALOG_ALLIANCE_RENAME;

        public void Open()
        {
            var member = Character.AllianceMember;
            if (member == null || !member.IsBoss)
            {
                Character.Client.Send(new AllianceModificationResultMessage((byte)AllianceResult.RequirementUnmet));
                return;
            }

            Character.SetDialog(this);
            Character.Client.Send(new AllianceModificationStartedMessage(true, true, true));
        }

        public void Close()
        {
            Character.CloseDialog(this);
            DialogHandler.SendLeaveDialogMessage(Character.Client, DialogType);
        }

        public void Modify(string name, string tag, SocialEmblem emblem)
        {
            var alliance = Character.AllianceMember?.Alliance;
            if (alliance == null || !Character.AllianceMember.IsBoss)
            {
                Character.Client.Send(new AllianceModificationResultMessage((byte)AllianceResult.RequirementUnmet));
                return;
            }

            var result = AllianceResult.Ok;

            if (name != null && tag != null)
            {
                name = name.Trim();
                tag = tag.Trim();

                if (!AllianceManager.IsValidName(name))
                    result = AllianceResult.NameInvalid;
                else if (!AllianceManager.IsValidTag(tag))
                    result = AllianceResult.TagInvalid;
                else if (!string.Equals(name, alliance.Name, System.StringComparison.OrdinalIgnoreCase) && AllianceManager.Instance.NameExists(name))
                    result = AllianceResult.NameAlreadyExists;
                else if (!string.Equals(tag, alliance.Tag, System.StringComparison.OrdinalIgnoreCase) && AllianceManager.Instance.TagExists(tag))
                    result = AllianceResult.TagAlreadyExists;
            }

            if (result == AllianceResult.Ok && emblem != null && (emblem.SymbolShape < 0 || emblem.BackgroundShape < 0))
                result = AllianceResult.EmblemInvalid;

            if (result == AllianceResult.Ok)
            {
                if (name != null && tag != null)
                    alliance.Rename(name, tag);

                if (emblem != null)
                    alliance.SetEmblem(emblem);
            }

            Character.Client.Send(new AllianceModificationResultMessage((byte)result));

            if (result == AllianceResult.Ok)
                Close();
        }
    }
}
