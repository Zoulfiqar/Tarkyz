; Tarkyz - l'installateur en un seul fichier (Inno Setup 6, gratuit).
; Il ne fait que porter le paquet et lancer installer\install.ps1, le même script que l'essai sur GitHub
; vérifie à chaque version : une seule façon d'installer, déjà éprouvée.
; Compilé par GitHub :  iscc /DPaquet=<dossier avec build\, installer\, extension\> /DVersion=0.4.0 installer\tarkyz.iss

#ifndef Paquet
  #define Paquet "..\paquet"
#endif
#ifndef Version
  #define Version "0.0.0"
#endif

[Setup]
AppId={{9357A211-322F-4145-9A07-4E5FE1DA1C23}
AppName=Tarkyz
AppVersion={#Version}
AppPublisher=Tarkyz
AppPublisherURL=https://github.com/Zoulfiqar/Tarkyz
VersionInfoVersion={#Version}
; SignPath vérifie que le produit s'appelle Tarkyz et porte exactement la version des autres fichiers.
VersionInfoTextVersion={#Version}
VersionInfoProductVersion={#Version}
VersionInfoProductTextVersion={#Version}
VersionInfoProductName=Tarkyz
VersionInfoCompany=Tarkyz
VersionInfoCopyright=Licence MIT
OutputBaseFilename=Tarkyz-installation
OutputDir={#Paquet}\..\installateur
SetupIconFile=..\src\Tarkyz.UI\Tarkyz.ico
WizardStyle=modern
; Aux couleurs de Tarkyz : la prairie sous le verre forêt, comme la colonne de l'appli. Les .bmp sont faits
; à partir des .png d'images\ juste avant la compilation (voir build.yml), pour 100 à 250 % de zoom.
WizardImageFile=images\grande-100.bmp,images\grande-150.bmp,images\grande-200.bmp,images\grande-250.bmp
WizardSmallImageFile=images\petite-100.bmp,images\petite-150.bmp,images\petite-200.bmp,images\petite-250.bmp
DisableWelcomePage=no
; Les services et le fichier hosts demandent les droits administrateur ; un Windows 10 ou 11 64 bits.
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
; install.ps1 choisit le dossier (Program Files\Tarkyz), et la désinstallation passe par Paramètres > Applications.
CreateAppDir=no
Uninstallable=no
DisableProgramGroupPage=yes
DisableReadyPage=yes
CloseApplications=no
ShowLanguageDialog=no
Compression=lzma2/max
SolidCompression=yes

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"; InfoBeforeFile: "avant-installation.fr.txt"
Name: "english"; MessagesFile: "compiler:Default.isl"; InfoBeforeFile: "avant-installation.en.txt"

[CustomMessages]
french.Services=Installation des services Windows de Tarkyz…
english.Services=Installing the Tarkyz Windows services…
french.Failed=L'installation n'a pas abouti. Le détail est dans :%n%1
english.Failed=The installation did not finish. The details are in:%n%1

[Messages]
french.SetupWindowTitle=Installation de %1
english.SetupWindowTitle=%1 Setup
french.WelcomeLabel1=Bienvenue dans Tarkyz
english.WelcomeLabel1=Welcome to Tarkyz
french.WelcomeLabel2=Tarkyz va s'installer sur ton PC : les applis et les sites qui te distraient se ferment quand tu l'as décidé, et le calme revient.%n%nÇa prend moins d'une minute. Tu peux le retirer quand tu veux, depuis Paramètres → Applications.
english.WelcomeLabel2=Tarkyz will be installed on your PC: the apps and sites that distract you close when you decide, and calm comes back.%n%nIt takes less than a minute. You can remove it whenever you want, from Settings → Apps.
french.ClickNext=Clique sur Suivant pour continuer.
english.ClickNext=Click Next to continue.
french.WizardInfoBefore=Avant d'installer
english.WizardInfoBefore=Before installing
french.InfoBeforeLabel=Voilà ce que Tarkyz va faire sur ton PC.
english.InfoBeforeLabel=Here is what Tarkyz will do on your PC.
french.InfoBeforeClickLabel=Quand tu es prêt, clique sur Installer.
english.InfoBeforeClickLabel=When you are ready, click Install.
french.WizardInstalling=Installation en cours
english.WizardInstalling=Installing
french.InstallingLabel=Encore quelques secondes.
english.InstallingLabel=Just a few more seconds.
french.FinishedHeadingLabel=Tarkyz est installé
english.FinishedHeadingLabel=Tarkyz is installed
french.FinishedLabelNoIcons=Il vient de s'ouvrir. Tu le retrouveras près de l'horloge et dans le menu Démarrer.%n%nL'extension pour ton navigateur, si tu la veux, t'attend dans C:\Program Files\Tarkyz\Extension.
english.FinishedLabelNoIcons=It has just opened. You will find it near the clock and in the Start menu.%n%nThe browser extension, if you want it, is waiting in C:\Program Files\Tarkyz\Extension.
french.FinishedLabel=Il vient de s'ouvrir. Tu le retrouveras près de l'horloge et dans le menu Démarrer.%n%nL'extension pour ton navigateur, si tu la veux, t'attend dans C:\Program Files\Tarkyz\Extension.
english.FinishedLabel=It has just opened. You will find it near the clock and in the Start menu.%n%nThe browser extension, if you want it, is waiting in C:\Program Files\Tarkyz\Extension.
french.ClickFinish=Bonne concentration !
english.ClickFinish=Enjoy the calm!

[Files]
; Tout part dans un dossier temporaire, effacé à la fin : install.ps1 met chaque chose à sa place.
Source: "{#Paquet}\build\*"; DestDir: "{tmp}\Tarkyz\build"; Flags: recursesubdirs createallsubdirs ignoreversion
Source: "{#Paquet}\installer\*.ps1"; DestDir: "{tmp}\Tarkyz\installer"; Flags: ignoreversion
Source: "{#Paquet}\extension\*"; DestDir: "{tmp}\Tarkyz\extension"; Flags: recursesubdirs createallsubdirs ignoreversion

[Code]
const
  { Les couleurs du thème « clairière », en $BBVVRR comme Windows les attend. }
  Paper = $E3EFF3;   { #F3EFE3 }
  Raised = $EFF8FB;  { #FBF8EF }
  Forest = $1F3624;  { #24361F }
  Muted = $52635B;   { #5B6352 }

var
  Failed: Boolean;

procedure InitializeWizard;
begin
  WizardForm.Color := Paper;
  WizardForm.WelcomePage.Color := Paper;
  WizardForm.InnerPage.Color := Paper;
  WizardForm.FinishedPage.Color := Paper;
  WizardForm.MainPanel.Color := Raised;
  WizardForm.InfoBeforeMemo.Color := Raised;
  WizardForm.WelcomeLabel1.Font.Color := Forest;
  WizardForm.FinishedHeadingLabel.Font.Color := Forest;
  WizardForm.PageNameLabel.Font.Color := Forest;
  WizardForm.PageDescriptionLabel.Font.Color := Muted;
end;

{ Un chemin entre apostrophes pour PowerShell : une apostrophe dans le nom (O'Neil) est doublée. }
function Quoted(const Path: String): String;
begin
  Result := Path;
  StringChangeEx(Result, '''', '''''', True);
  Result := '''' + Result + '''';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Root, Log, Command: String;
  Code: Integer;
begin
  if CurStep <> ssPostInstall then Exit;

  WizardForm.StatusLabel.Caption := CustomMessage('Services');
  WizardForm.ProgressGauge.Style := npbstMarquee;

  Root := ExpandConstant('{tmp}\Tarkyz');
  Log := ExpandConstant('{%TEMP}\Tarkyz-installation.log');
  Command := '-NoProfile -ExecutionPolicy Bypass -Command "try { & ' + Quoted(Root + '\installer\install.ps1')
    + ' -Prebuilt ' + Quoted(Root + '\build') + ' *> ' + Quoted(Log) + '; exit 0 }'
    + ' catch { $_ | Out-File -Append -FilePath ' + Quoted(Log) + '; exit 1 }"';

  Failed := not Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Command, Root,
    SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0);

  WizardForm.ProgressGauge.Style := npbstNormal;
  if Failed then
    SuppressibleMsgBox(FmtMessage(CustomMessage('Failed'), [Log]), mbCriticalError, MB_OK, IDOK);
end;

{ En silence (l'essai sur GitHub), un échec se voit au code de sortie. }
function GetCustomSetupExitCode: Integer;
begin
  if Failed then Result := 1 else Result := 0;
end;