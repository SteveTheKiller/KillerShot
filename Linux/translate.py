"""Translates KillerShot's WPF XAML into Linux/gen. Run it before every Linux build.
The translator itself is the family's, in Kit/wpf2ava.py; this file holds only what is KillerShot's."""
import os, re, sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.join(os.path.dirname(os.path.abspath(__file__)),'Kit'))
import wpf2ava as w
w.configure(namespaces='xmlns:editor="using:KillerShot.Editor" xmlns:files="using:KillerShot.Files" xmlns:shellns="using:KillerShot.Files" '
    'xmlns:models="using:KillerShot.Files" xmlns:kc="using:KillerShot.Controls" xmlns:kui="using:KillerShot.Controls" xmlns:sys="using:System"')
def controls_local(f):
    """The header says local: is KillerShot.Shell, as MainWindow and LibraryView mean it; in the files whose local: is
    KillerShot.Controls the prefix becomes controls: as each one is written."""
    def go():
        real=w.write
        def write(p,s):
            src=os.path.join(w.SRC,p[:-6]+'.xaml') if p.endswith('.axaml') else ''
            if src and 'xmlns:local="clr-namespace:KillerShot.Controls"' in open(src,encoding='utf-8').read():
                s=re.sub(r'(?<![\w:])local:','controls:',s)
            real(p,s)
        w.write=write
        try: f()
        finally: w.write=real
    return go
w.themes_and_languages()
w.run('Controls.xaml',lambda:w.dictionary('Controls/Controls.xaml'))
w.run('App.xaml',lambda:w.dictionary('App.xaml',None,'AppStyles.axaml'))
w.run('FilesStyles.xaml',lambda:w.dictionary('Controls/FilesStyles.xaml'))
w.run('MainWindow.xaml',lambda:w.window('Shell/MainWindow'))
def page(p,ns):
    """A WPF UserControl, under the compat layer's, with its events hooked when it loads."""
    w.write(p+'.axaml',w.control(w.begin(p))); w.hooks(p,ns,os.path.basename(p),True)
w.run('pages',controls_local(lambda:[page(p,ns) for p,ns in(('Files/FilesView','KillerShot.Files'),('Files/FilesWorkspace','KillerShot.Files'),
    ('Shell/LibraryView','KillerShot.Shell'),('Controls/DialogTitleBar','KillerShot.Controls'))]))
w.run('dialogs',controls_local(lambda:[w.dialog('Controls/'+d) for d in('AlbumsDialog','AppSettingsDialog','ConfirmDialog','CustomizeToolbarDialog',
    'FileDialog','PromptDialog','RecordingStorageDialog','RedactDialog')]))
w.report()
