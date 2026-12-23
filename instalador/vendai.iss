; Instalador do Vendaí (Inno Setup 6). Monte com build\publish-desktop.ps1.
; Instala só para o usuário do Windows, sem pedir senha de administrador. Os dados da loja ficam em
; %LocalAppData%\StoreManager, fora da pasta do programa: atualizar ou remover não mexe neles.
#ifndef Versao
  #define Versao "0.0.0"
#endif
#define Nome "Vendaí"
#define Exe "StoreManager.exe"

[Setup]
; Nunca mude o AppId: é ele que faz a versão nova atualizar a antiga.
AppId={{6E0B7C52-3D0F-4C55-9B7E-5F1C2A9D8E41}
AppName={#Nome}
AppVersion={#Versao}
AppVerName={#Nome} {#Versao}
AppPublisher={#Nome}
VersionInfoVersion={#Versao}
DefaultDirName={localappdata}\Programs\Vendai
DisableDirPage=no
DisableProgramGroupPage=yes
DisableWelcomePage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
; O Vendaí cria este nome enquanto está aberto (Program.cs).
AppMutex=VendaiAberto
LicenseFile=termos.txt
OutputDir=..\releases
OutputBaseFilename=Instalar-Vendai-{#Versao}
SetupIconFile=..\src\StoreManager.Desktop\Assets\app.ico
UninstallDisplayIcon={app}\{#Exe}
UninstallDisplayName={#Nome}
WizardStyle=modern
WizardImageFile=lateral.bmp
WizardSmallImageFile=canto.bmp
Compression=lzma2/max
SolidCompression=yes

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Messages]
WelcomeLabel1=Bem-vindo ao [name]
WelcomeLabel2=O [name] cuida do caixa, dos pedidos e do cardápio da sua loja.%n%nA instalação leva cerca de um minuto e já traz tudo o que o programa precisa. Não é preciso internet nem senha de administrador.
FinishedHeadingLabel=Tudo pronto!
FinishedLabel=O [name] foi instalado neste computador. Na primeira vez, ele mostra um código para você mandar a quem te vendeu o [name] e receber a ativação.
ClickNext=Clique em Avançar para continuar ou em Cancelar para sair.
WizardLicense=Termos de uso
LicenseLabel=Leia com calma antes de continuar.
LicenseLabel3=Estes são os termos de uso do Vendaí. Você precisa aceitar para instalar.
LicenseAccepted=Eu &aceito os termos
LicenseNotAccepted=Eu &não aceito os termos
WizardSelectDir=Onde instalar
SelectDirDesc=Em qual pasta o [name] deve ficar?
SelectDirLabel3=O [name] vai ser instalado nesta pasta.
SelectDirBrowseLabel=Se não souber, deixe como está e clique em Avançar. Para escolher outra pasta, clique em Procurar.
DiskSpaceMBLabel=São necessários pelo menos [mb] MB livres no disco.
WizardSelectTasks=Atalho
SelectTasksDesc=Quer deixar o [name] à mão?
SelectTasksLabel2=O [name] sempre aparece no menu Iniciar. Marque abaixo se também quiser um atalho na área de trabalho.
WizardReady=Pronto para instalar
ReadyLabel1=Já temos tudo para instalar o [name].
ReadyLabel2a=Clique em Instalar para começar ou em Voltar para mudar alguma coisa.
InstallingLabel=Aguarde enquanto o [name] é instalado.
ClickFinish=Clique em Concluir para fechar o instalador.
SetupAppRunningError=O %1 está aberto. Guarde o pedido que estiver na tela, feche o %1 e clique em OK para continuar.
UninstallAppRunningError=O %1 está aberto. Guarde o pedido que estiver na tela, feche o %1 e clique em OK para continuar.
ConfirmUninstall=Quer remover o %1 deste computador?%n%nOs dados da loja (vendas, produtos e clientes) continuam guardados. Se instalar de novo, eles voltam.

[Tasks]
Name: "desktopicon"; Description: "Criar um atalho na área de trabalho"

[InstallDelete]
; Sobra de versão anterior não se mistura com a nova.
Type: filesandordirs; Name: "{app}\whatsapp"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "termos.txt"; DestDir: "{app}"; DestName: "Termos de uso.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#Nome}"; Filename: "{app}\{#Exe}"
Name: "{autodesktop}\{#Nome}"; Filename: "{app}\{#Exe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#Exe}"; Description: "Abrir o {#Nome} agora"; Flags: nowait postinstall skipifsilent
