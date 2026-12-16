"""Translates KillerShot's WPF XAML into Linux/gen. Run it before every Linux build.
The translator itself is the family's, in Kit/wpf2ava.py; this file holds only what is KillerShot's."""
import os, sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.join(os.path.dirname(os.path.abspath(__file__)),'Kit'))
import wpf2ava as w
w.configure(namespaces='xmlns:editor="using:KillerShot.Editor"')
w.themes_and_languages()
w.run('Controls.xaml',lambda:w.dictionary('Controls/Controls.xaml'))
w.run('App.xaml',lambda:w.dictionary('App.xaml',None,'AppStyles.axaml'))
w.run('MainWindow.xaml',lambda:w.window('Shell/MainWindow'))
w.report()
