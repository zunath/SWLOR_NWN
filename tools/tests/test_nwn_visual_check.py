"""Profile boundaries plus opt-in real Windows isolation/lifetime checks."""
from pathlib import Path
import json
import ctypes
import struct
from types import SimpleNamespace
import os
import socket
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch, Mock

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from nwn_visual_check import offline_client, private_desktop, profile, module, firewall, cleanup_state
from nwn_visual_check.__main__ import parse_captures, log_records, main
from nwn_visual_check.result import ClientRun
from nwn_visual_check.process_job import ProcessJob
from nwn_visual_check.native_frames import NativeFrames


def setUpModule():
    global cleanup_temporary, cleanup_patch
    cleanup_temporary=tempfile.TemporaryDirectory(prefix='swlor-cleanup-tests-')
    cleanup_patch=patch.object(cleanup_state,'state_root',return_value=Path(cleanup_temporary.name)/'records')
    cleanup_patch.start()


def tearDownModule():
    try:
        offline_client.retry_retained_processes()
    finally:
        offline_client._shutdown_outcomes.clear()
        cleanup_patch.stop()
        cleanup_temporary.cleanup()


def archive_resources(path):
    data=path.read_bytes()
    count=struct.unpack_from('<I',data,16)[0]
    keys,resources=struct.unpack_from('<II',data,24)
    found={}
    for index in range(count):
        name,resource,kind=struct.unpack_from('<16sIH',data,keys+index*24)
        offset,size=struct.unpack_from('<II',data,resources+resource*8)
        found[(name.rstrip(bytes([0])),kind)]=data[offset:offset+size]
    return found


class LogMarkerTests(unittest.TestCase):
    def test_complete_timestamped_payloads_do_not_match_substrings(self):
        log='[Tue Oct 13 18:51:14] VISUAL_READY_PENDING\r\n[Tue Oct 13 18:51:15] prefix VISUAL_READY\r\n'
        self.assertNotIn('VISUAL_READY',log_records(log))
        self.assertNotIn('VISUAL',log_records(log))
        self.assertIn('VISUAL_READY',log_records(log+'[Tue Oct 13 18:51:16] VISUAL_READY\r\n'))
        self.assertIn('COMPLETE',log_records('COMPLETE\n'))

    def test_marker_line_breaks_and_surrounding_spaces_are_rejected(self):
        for marker in ('READY\rhidden','READY\nhidden',' READY','READY '):
            with self.subTest(marker=marker),self.assertRaises(ValueError):
                parse_captures([marker+'=close'])


class CleanupJournalTests(unittest.TestCase):
    def test_invalid_native_process_ids_cannot_be_persisted(self):
        owned=profile.create_profile()
        try:
            for pid in (0,-1,0x100000000,True):
                with self.subTest(pid=pid),self.assertRaises(ValueError):
                    cleanup_state.retain_profile(owned,pid=pid)
            self.assertEqual(cleanup_state.pending_profiles(),[])
        finally:
            profile.cleanup(owned)

    def test_profile_recovery_checks_active_pid_and_original_ownership_token(self):
        owned=profile.create_profile()
        token=cleanup_state.retain_profile(owned,pid=123)
        marker=owned/profile.MARKER
        original=marker.read_text()
        try:
            with patch.object(cleanup_state,'process_is_running',return_value=True):
                with self.assertRaises(ExceptionGroup):
                    offline_client.retry_retained_processes()
            self.assertTrue(owned.exists())
            changed=json.loads(original);changed['token']='c'*32
            marker.write_text(json.dumps(changed))
            with patch.object(cleanup_state,'process_is_running',return_value=False):
                with self.assertRaises(ExceptionGroup):
                    offline_client.retry_retained_processes()
            self.assertTrue(owned.exists())
            self.assertEqual(cleanup_state.pending_profiles()[0]['token'],token)
        finally:
            marker.write_text(original)
            cleanup_state.retain_profile(owned)
            offline_client.retry_retained_processes()

    def test_exhausted_bounded_retry_recovers_after_memory_is_discarded(self):
        name='swlor-review-'+'b'*32
        userenv=Mock()
        userenv.DeleteAppContainerProfile.side_effect=[-1]*4+[0]
        try:
            with self.assertRaises(OSError):
                offline_client._release_appcontainer_profile(userenv,name)
            with patch.object(offline_client.time,'sleep'):
                with self.assertRaises(ExceptionGroup):
                    offline_client.retry_cleanup_before_exit()
            self.assertEqual(cleanup_state.pending_containers(),[name])
            offline_client._retained_containers.clear()
            with patch.object(offline_client,'_container_api',return_value=userenv):
                offline_client.retry_retained_processes()
            self.assertEqual(cleanup_state.pending_containers(),[])
            self.assertNotIn(name,offline_client._retained_containers)
        finally:
            offline_client._retained_containers.pop(name,None)
            cleanup_state.forget_container(name)

    def test_unrelated_malformed_record_does_not_strand_owned_profile(self):
        owned=profile.create_profile()
        (owned/'hak/staged.hak').write_bytes(b'staged input')
        root=cleanup_state.state_root();root.mkdir(parents=True,exist_ok=True)
        unrelated=root/'unrelated.json'
        unrelated.write_text('{invalid JSON')
        try:
            cleanup_state.remove_owned_profile(owned)
            self.assertFalse(owned.exists())
            self.assertEqual(unrelated.read_text(),'{invalid JSON')
            with self.assertRaises(ValueError):
                cleanup_state.pending_profiles()
        finally:
            unrelated.unlink()
            if owned.exists():
                profile.cleanup(owned)

    def test_local_cleanup_failure_is_journaled_despite_unrelated_error(self):
        owned=profile.create_profile()
        root=cleanup_state.state_root();root.mkdir(parents=True,exist_ok=True)
        unrelated=root/'unrelated.json'
        unrelated.write_text('{invalid JSON')
        token=json.loads((owned/profile.MARKER).read_text())['token']
        try:
            with self.assertRaisesRegex(OSError,'Locked input'):
                cleanup_state.remove_owned_profile(owned,cleanup=Mock(side_effect=OSError('Locked input')))
            record=root/('profile-'+token+'.json')
            self.assertEqual(json.loads(record.read_text())['profile'],str(owned))
            self.assertEqual(unrelated.read_text(),'{invalid JSON')
            cleanup_state.remove_owned_profile(owned)
            self.assertFalse(owned.exists())
            self.assertFalse(record.exists())
        finally:
            unrelated.unlink()
            if owned.exists():
                profile.cleanup(owned)
            cleanup_state.forget_profile(token)

    def test_owned_log_intent_is_retained_despite_unrelated_error(self):
        owned=profile.create_profile()
        engine=owned/'logs/nwengineLog1.txt'
        engine.parent.mkdir();engine.write_text('sole diagnostic copy')
        (owned/'hak/staged.hak').write_bytes(b'staged input')
        token=cleanup_state.retain_profile(owned,engine_log_marker_pending=True)
        root=cleanup_state.state_root()
        unrelated=root/'unrelated.json'
        unrelated.write_text('{invalid JSON')
        try:
            cleanup_state.remove_owned_profile(owned)
            self.assertEqual(engine.read_text(),'sole diagnostic copy')
            self.assertFalse((owned/'hak').exists())
            self.assertTrue((owned/profile.ENGINE_LOG_RECOVERY).is_file())
            self.assertTrue((root/('profile-'+token+'.json')).exists())
            self.assertEqual(unrelated.read_text(),'{invalid JSON')
        finally:
            unrelated.unlink()
            if owned.exists():
                profile.cleanup(owned)
            cleanup_state.forget_profile(token)

    def test_nonowned_records_fail_before_calling_native_deletion(self):
        root=cleanup_state.state_root();root.mkdir(parents=True,exist_ok=True)
        record=root/'unrelated.json'
        record.write_text(json.dumps({'name':'ordinary-user-profile'}))
        try:
            with patch.object(offline_client,'_container_api') as api:
                with self.assertRaises(ExceptionGroup):
                    offline_client.retry_retained_processes()
                api.assert_not_called()
        finally:
            record.unlink()


class ProfileBoundaryTests(unittest.TestCase):
    def setUp(self):
        self.owned = profile.create_profile()
        self.command = ['nwmain.exe','-userdirectory',str(self.owned)]

    def tearDown(self):
        profile.cleanup(self.owned)

    def validate(self):
        profile.validate_profile(self.owned,self.command,5)

    def settings(self,old,new):
        path = self.owned/'settings.tml'
        path.write_text(path.read_text().replace(old,new))

    def test_generated_profile_is_silent_private_and_background_ready(self):
        self.validate()

    def test_anisotropic_filtering_option_is_written_and_validated(self):
        import tomllib
        settings = tomllib.loads((self.owned/'settings.tml').read_text())
        self.assertEqual(settings['graphics']['video']['anisotropic-filtering']['mode'], 1)
        owned = profile.create_profile(16)
        try:
            settings = tomllib.loads((owned/'settings.tml').read_text())
            self.assertEqual(settings['graphics']['video']['anisotropic-filtering']['mode'], 16)
            profile.validate_profile(owned,['nwmain.exe','-userdirectory',str(owned)],5)
        finally:
            profile.cleanup(owned)
        with self.assertRaises(ValueError):
            profile.create_profile(3)

    def test_fresh_profile_accepts_its_first_native_screenshot(self):
        from PIL import Image

        frames = NativeFrames.__new__(NativeFrames)
        frames.directory = self.owned/'screenshots'
        frames.window = 1
        frames.frame = None
        frames.user = Mock()
        native = frames.directory/'NWN0000.tga'

        def screenshot(_, message, *_args):
            if message == 0x101:
                image = Image.new('RGB', (1280, 720), 'black')
                image.paste('white', (640, 0, 1280, 720))
                image.save(native)
            return True

        frames.user.PostMessageW.side_effect = screenshot
        output = self.owned/'first.png'
        frames.save(output)
        with Image.open(output) as captured:
            self.assertEqual(captured.size, (1280, 720))
            self.assertEqual(captured.getpixel((1000, 360)), (255, 255, 255))
        self.assertFalse(native.exists())

    def test_native_screenshot_propagates_nonsharing_delete_error(self):
        from PIL import Image

        frames = NativeFrames.__new__(NativeFrames)
        frames.directory = self.owned/'screenshots'
        frames.window = 1
        frames.frame = None
        frames.user = Mock()
        native = frames.directory/'NWN0000.tga'

        def screenshot(_, message, *_args):
            if message == 0x101:
                Image.new('RGB', (1280, 720), 'green').save(native)
            return True

        frames.user.PostMessageW.side_effect = screenshot
        error = PermissionError('Access denied')
        error.winerror = 5
        with patch.object(Path, 'unlink', side_effect=error):
            with self.assertRaises(PermissionError) as caught:
                frames.wait_for_fresh()
        self.assertIs(caught.exception, error)
        self.assertIsNone(frames.frame)
        self.assertEqual(frames.user.PostMessageW.call_count, 2)

    @unittest.skipUnless(sys.platform=='win32','Windows screenshot writer sharing semantics')
    def test_native_screenshot_waits_for_writer_delete_lock(self):
        from PIL import Image

        frames=NativeFrames.__new__(NativeFrames)
        frames.directory=self.owned/'screenshots'
        frames.window=1
        frames.frame=None
        frames.user=Mock()
        native=frames.directory/'NWN0000.tga'
        kernel=ctypes.WinDLL('kernel32',use_last_error=True)
        kernel.CreateFileW.argtypes=[ctypes.c_wchar_p,ctypes.c_uint32,ctypes.c_uint32,
                                    ctypes.c_void_p,ctypes.c_uint32,ctypes.c_uint32,ctypes.c_void_p]
        kernel.CreateFileW.restype=ctypes.c_void_p
        kernel.CloseHandle.argtypes=[ctypes.c_void_p]
        handles=[]
        requests=[]

        def release(handle):
            if handle[0] is not None:
                kernel.CloseHandle(handle[0])
                handle[0]=None

        def screenshot(_,message,*_args):
            if message==0x101:
                if requests:
                    native.touch()
                target=frames.directory/f'NWN{len(requests):04}.tga'
                image=Image.new('RGB',(1280,720),'black' if not requests else 'green')
                image.paste('white',(640,0,1280,720))
                image.save(target)
                # Allow reads while the simulated client writer denies deletion.
                handle=[kernel.CreateFileW(str(target),0x80000000,1,None,3,0,None)]
                self.assertNotIn(handle[0],(None,ctypes.c_void_p(-1).value))
                handles.append(handle)
                requests.append(target)
            return True

        frames.user.PostMessageW.side_effect=screenshot
        try:
            output=self.owned/'writer-lock.png'
            frames.save(output)
            with Image.open(output) as captured:
                self.assertEqual(captured.size,(1280,720))
                self.assertEqual(captured.getpixel((1000,360)),(255,255,255))
            self.assertEqual(frames.user.PostMessageW.call_count,2)
            self.assertTrue(native.exists())
            # The writer closing can update its mtime after our next request.
            # This previously consumed raw image must never become a new frame.
            release(handles[0])
            second=self.owned/'second-writer-lock.png'
            frames.save(second)
            with Image.open(second) as captured:
                self.assertEqual(captured.getpixel((100,360)),(0,128,0))
            self.assertEqual(frames.user.PostMessageW.call_count,4)
        finally:
            for handle in handles:
                release(handle)

    @unittest.skipUnless(sys.platform=='win32','run() refuses non-Windows hosts before validating settings')
    def test_native_refusal_happens_before_process_creation(self):
        self.settings('volume=0.0','volume=0.5')
        with patch.object(offline_client.ctypes,'WinDLL',create=True) as native:
            with self.assertRaisesRegex(RuntimeError,'sound channels'):
                offline_client.run(self.command,profile=self.owned,cwd=self.owned,timeout=5)
        native.assert_not_called()

    def test_each_audio_channel_is_required(self):
        path=self.owned/'settings.tml'
        original=path.read_text()
        for channel in ('effects','music','streams','voices'):
            with self.subTest(channel=channel):
                path.write_text(original.replace(f'[sound.{channel}]\nvolume=0.0',f'[sound.{channel}]\nvolume=1.0'))
                with self.assertRaisesRegex(RuntimeError,'sound channels'):self.validate()
        path.write_text(original)

    def test_boolean_volume_is_not_numeric_silence(self):
        self.settings('volume=0.0','volume=false')
        with self.assertRaisesRegex(RuntimeError,'sound channels'):self.validate()

    def test_duplicate_userdirectory_is_refused(self):
        with self.assertRaisesRegex(RuntimeError,'validated profile'):
            profile.validate_profile(self.owned,self.command+['-userdirectory',str(self.owned.parent)],5)

    def test_intro_movies_cannot_bypass_silence(self):
        self.settings('[graphics.movies.intro]\nenabled=false','[graphics.movies.intro]\nenabled=true')
        with self.assertRaisesRegex(RuntimeError,'movies'):self.validate()

    def test_forbidden_listener_is_refused(self):
        self.settings('port=', 'unused-port=')
        with (self.owned/'settings.tml').open('a') as stream:stream.write('port=5121\n')
        with self.assertRaisesRegex(RuntimeError,'permitted port'):self.validate()

    def test_public_profile_is_refused(self):
        self.settings('public=false','public=true')
        with self.assertRaisesRegex(RuntimeError,'private local'):self.validate()

    def test_focus_pause_is_refused(self):
        self.settings('[game.auto-pause.on-focus-loss]\nenabled=false','[game.auto-pause.on-focus-loss]\nenabled=true')
        with self.assertRaisesRegex(RuntimeError,'without focus'):self.validate()

    def test_userdirectory_cannot_point_elsewhere(self):
        with self.assertRaisesRegex(RuntimeError,'validated profile'):
            profile.validate_profile(self.owned,['nwmain.exe','-userdirectory',str(self.owned.parent)],5)

    def test_existing_key_is_refused(self):
        (self.owned/'cdkey.ini').write_text('fixture only')
        with self.assertRaisesRegex(RuntimeError,'key-free'):self.validate()

    def test_ordinary_temp_directory_is_not_owned(self):
        with tempfile.TemporaryDirectory() as temporary:
            with self.assertRaisesRegex(RuntimeError,'owned temporary'):
                profile.validate_profile(Path(temporary),['nwmain.exe'],5)

    def test_hardlinks_to_shared_assets_are_refused(self):
        with tempfile.TemporaryDirectory() as temporary:
            original=Path(temporary)/'shared.hak';original.write_bytes(b'shared data')
            link=self.owned/'hak/shared.hak'
            try:
                os.link(original,link)
                with self.assertRaisesRegex(RuntimeError,'hardlinks'):self.validate()
            finally:
                link.unlink(missing_ok=True)
            self.assertEqual(original.read_bytes(),b'shared data')

    def test_staging_copies_do_not_share_source_file_identity(self):
        with tempfile.TemporaryDirectory() as temporary:
            source=Path(temporary)/'shared.hak';source.write_bytes(b'unchanged')
            target=self.owned/'hak/shared.hak';profile.copy_input(source,target)
            self.assertFalse(os.path.samefile(source,target))
            target.write_bytes(b'changed in isolated profile')
            self.assertEqual(source.read_bytes(),b'unchanged')

    def test_directory_junction_is_refused(self):
        with tempfile.TemporaryDirectory() as temporary:
            link=self.owned/'external'
            try:
                if sys.platform=='win32':
                    subprocess.run(['powershell','-NoProfile','-NonInteractive','-Command',f"New-Item -ItemType Junction -Path '{link}' -Value '{temporary}' | Out-Null"],check=True,capture_output=True,timeout=20)
                else:
                    link.symlink_to(temporary,target_is_directory=True)
                with self.assertRaisesRegex(RuntimeError,'reparse'):self.validate()
            finally:
                if link.is_junction():link.rmdir()
                elif link.is_symlink():link.unlink()

    def test_timeout_is_bounded_before_native_start(self):
        for timeout in (0,-1,601,float('inf'),float('nan')):
            with self.subTest(timeout=timeout),self.assertRaises(ValueError):
                profile.validate_profile(self.owned,self.command,timeout)

    def test_capture_filenames_cannot_escape_output(self):
        for value in ('READY=../escape','READY=bad/name','READY=','missing'):
            with self.subTest(value=value),self.assertRaises(ValueError):parse_captures([value])
        with self.assertRaisesRegex(ValueError,'unique'):parse_captures(['ONE=same','TWO=same'])
        self.assertEqual(parse_captures(['READY=close']),{'READY':'close'})


class ProfileCreationTests(unittest.TestCase):
    def test_final_directory_removal_failure_restores_the_ownership_marker(self):
        owned=profile.create_profile()
        rmdir=Path.rmdir
        failed=[]
        def fail_once(path,*args,**kwargs):
            if path==owned and not failed:
                failed.append(True)
                raise OSError('Transient directory lock')
            return rmdir(path,*args,**kwargs)
        try:
            with patch.object(Path,'rmdir',fail_once):
                with self.assertRaisesRegex(OSError,'Transient directory lock'):
                    profile.cleanup(owned)
            profile.validate_owned(owned)
            profile.cleanup(owned)
            self.assertFalse(owned.exists())
        finally:
            if owned.exists():profile.cleanup(owned)

    def test_missing_or_partial_marker_write_cleans_fresh_directory(self):
        mkdtemp = tempfile.mkdtemp
        write_text = Path.write_text
        for partial in (False, True):
            with self.subTest(partial=partial):
                created = []
                def allocate(*args, **kwargs):
                    result = mkdtemp(*args, **kwargs)
                    created.append(Path(result))
                    return result
                def fail_marker(path, *args, **kwargs):
                    if path.name == profile.MARKER:
                        if partial:
                            write_text(path, '{partial')
                        raise OSError('Marker storage failed')
                    return write_text(path, *args, **kwargs)
                with patch.object(profile.tempfile,'mkdtemp',allocate),patch.object(Path,'write_text',fail_marker):
                    with self.assertRaisesRegex(OSError,'Marker storage failed'):
                        profile.create_profile()
                self.assertEqual(len(created),1)
                self.assertFalse(created[0].exists())


class FirewallStateTests(unittest.TestCase):
    def setUp(self):
        # The probe itself is Windows-only; supply its Windows constants so the parsing runs anywhere.
        for patcher in (patch.dict(os.environ,{'SystemRoot':r'C:\Windows'}),
                        patch.object(firewall.subprocess,'CREATE_NO_WINDOW',0x08000000,create=True)):
            patcher.start()
            self.addCleanup(patcher.stop)

    def test_structured_booleans_accept_enabled_profiles_without_display_labels(self):
        output=subprocess.CompletedProcess([],0,stdout='[true,true,true]',stderr='')
        with patch.object(firewall.subprocess,'run',return_value=output) as run:
            firewall.require_firewall()
        command=run.call_args.args[0]
        self.assertIn('ActiveStore',command[-1])
        self.assertNotIn('netsh',command)

    def test_disabled_missing_or_untyped_state_fails_closed(self):
        for value in ('[true,false,true]','[true,true]','["True","True","True"]','[1,1,1]','null','{}'):
            with self.subTest(value=value),patch.object(firewall.subprocess,'run',
                    return_value=subprocess.CompletedProcess([],0,stdout=value,stderr='')):
                with self.assertRaises(RuntimeError):
                    firewall.require_firewall()


class RetainedCleanupTests(unittest.TestCase):
    def test_retry_removes_owned_profile_before_dropping_record(self):
        owned=profile.create_profile()
        (owned/'hak/copied.hak').write_bytes(b'copied input')
        kernel=Mock()
        kernel.WaitForSingleObject.return_value=0
        kernel.CloseHandle.return_value=True
        process=SimpleNamespace(hProcess=111,hThread=112)
        job=Mock();desktop=Mock();pid=0x7ffffffd
        offline_client._retained_processes[pid]=(kernel,process,job,desktop,owned)
        try:
            rmtree=profile.shutil.rmtree
            def refuse_hak_removal(path,*args,**kwargs):
                if Path(path)==owned/'hak':
                    raise OSError('Temporary cleanup refusal')
                return rmtree(path,*args,**kwargs)
            with patch.object(profile.shutil,'rmtree',refuse_hak_removal):
                with self.assertRaises(ExceptionGroup):
                    offline_client.retry_retained_processes()
            self.assertTrue(owned.exists())
            self.assertIn(pid,offline_client._retained_processes)
            kernel.CloseHandle.assert_not_called()
            offline_client.retry_retained_processes()
            self.assertFalse(owned.exists())
            self.assertNotIn(pid,offline_client._retained_processes)
            self.assertEqual(kernel.CloseHandle.call_count,2)
            desktop.close.assert_called_once()
        finally:
            offline_client._retained_processes.pop(pid,None)
            if owned.exists():profile.cleanup(owned)

    def test_failed_container_deletion_remains_retryable_until_success(self):
        name='swlor-review-'+'a'*32
        userenv=Mock()
        userenv.DeleteAppContainerProfile.side_effect=[-2147024891,-2147024891,0]
        try:
            with self.assertRaises(OSError):
                offline_client._release_appcontainer_profile(userenv,name)
            self.assertIn(name,offline_client._retained_containers)
            with self.assertRaises(ExceptionGroup):
                offline_client.retry_retained_processes()
            self.assertIn(name,offline_client._retained_containers)
            offline_client.retry_retained_processes()
            self.assertNotIn(name,offline_client._retained_containers)
            self.assertEqual(userenv.DeleteAppContainerProfile.call_count,3)
        finally:
            offline_client._retained_containers.pop(name,None)

    @unittest.skipUnless(sys.platform=='win32','Native ABI requires Windows')
    def test_resume_failure_is_unsigned_and_reported(self):
        callback=ctypes.WINFUNCTYPE(ctypes.wintypes.DWORD,ctypes.wintypes.HANDLE)(lambda _:0xffffffff)
        callback.restype=ctypes.c_int  # Match the undeclared ctypes default.
        kernel=SimpleNamespace(ResumeThread=callback)
        with self.assertRaises(OSError):
            offline_client._resume_thread(kernel,1)
        self.assertIs(callback.restype,ctypes.wintypes.DWORD)


class FixtureCompilerTests(unittest.TestCase):
    def test_nonzero_clean_include_skip_is_accepted_but_diagnostics_are_not(self):
        for output,accepted in (
                ('0 successful, 1 skipped, 0 errored',True),
                ('fixture.nss(2): ERROR: broken\n0 successful, 1 skipped, 0 errored',False),
                ('0 successful, 1 skipped, 1 errored',False)):
            with self.subTest(output=output),patch.object(module,'find_tool',return_value=Path('compiler.exe')), \
                    patch.object(module.subprocess,'run',return_value=subprocess.CompletedProcess([],623,stdout=output,stderr='')):
                args=(Path('staging/include.nss'),Path('profile'),Path('game/bin/win32/nwmain.exe'))
                if accepted:
                    module.compile_script(*args)
                else:
                    with self.assertRaises(RuntimeError):module.compile_script(*args)


class TilesetPackingTests(unittest.TestCase):
    def test_invalid_line_endings_fail_before_conversion_or_packing_without_changing_source(self):
        for payload in (b'[GENERAL]\nName=ZSF01\n', b'[GENERAL]\rName=ZSF01\r', b'[GENERAL]\r\nName=ZSF01\n'):
            for build in ('hak', 'module'):
                with self.subTest(payload=payload, build=build), tempfile.TemporaryDirectory() as temporary:
                    source=Path(temporary)/'source';source.mkdir()
                    tileset=source/'zsf01.SET';tileset.write_bytes(payload)
                    with patch.object(module,'find_tool') as find_tool, patch.object(module,'checked') as checked:
                        with self.assertRaisesRegex(ValueError,'zsf01.SET must use CRLF'):
                            if build=='hak': module.pack_hak(source,Path(temporary)/'review.hak')
                            else: module.build_module(source,Path(temporary)/'profile',Path('client/bin/win32/nwmain.exe'))
                        find_tool.assert_not_called()
                        checked.assert_not_called()
                    self.assertEqual(tileset.read_bytes(),payload)


@unittest.skipUnless(sys.platform=='win32' and os.environ.get('SWLOR_NATIVE_ISOLATION_TESTS')=='1','Set SWLOR_NATIVE_ISOLATION_TESTS=1 for actual fixture tools')
class NativeFixtureTests(unittest.TestCase):
    def test_crlf_tileset_survives_hak_and_module_packing(self):
        owned=profile.create_profile()
        with tempfile.TemporaryDirectory() as temporary:
            source=Path(temporary)/'source';source.mkdir()
            payload=b'[GENERAL]\r\nName=ZSF01\r\nType=SET\r\n'
            (source/'zsf01.set').write_bytes(payload)
            (source/'module.ifo').write_bytes(b'fixture resource')
            try:
                hak=Path(temporary)/'review.hak'
                module.pack_hak(source,hak,os.environ.get('SWLOR_NWN_TOOLS'))
                packed=module.build_module(source,owned,module.discover_client(),os.environ.get('SWLOR_NWN_TOOLS'))
                for archive in (hak,packed):
                    self.assertEqual(archive_resources(archive)[(b'zsf01',2013)],payload)
                self.assertEqual((source/'zsf01.set').read_bytes(),payload)
            finally:
                profile.cleanup(owned)

    def test_local_include_is_staged_before_alphabetically_earlier_entry_point(self):
        owned=profile.create_profile()
        with tempfile.TemporaryDirectory() as temporary:
            source=Path(temporary)
            (source/'module.ifo').write_bytes(b'fixture resource')
            (source/'aaa_entry.nss').write_text('#include "zzz_include"\nvoid main() { PrintInteger(ReviewValue()); }')
            (source/'zzz_include.nss').write_text('int ReviewValue() { return 7; }')
            try:
                output=module.build_module(source,owned,module.discover_client(),os.environ.get('SWLOR_NWN_TOOLS'))
                self.assertTrue(output.is_file())
                self.assertGreater((owned/'build/aaa_entry.ncs').stat().st_size,8)
                self.assertEqual((owned/'build/zzz_include.nss').read_text(),(source/'zzz_include.nss').read_text())
                self.assertFalse((owned/'build/zzz_include.ncs').exists())
            finally:
                profile.cleanup(owned)

    def test_module_lod_redirect_is_preserved_with_exact_payload(self):
        owned=profile.create_profile()
        with tempfile.TemporaryDirectory() as temporary:
            source=Path(temporary)
            payload=b'geometry\n'
            (source/'module.ifo').write_bytes(b'fixture resource')
            (source/'proxy.lod').write_bytes(payload)
            (source/'geometry.mdl').write_bytes(b'model payload')
            try:
                output=module.build_module(source,owned,module.discover_client(),os.environ.get('SWLOR_NWN_TOOLS'))
                self.assertEqual(archive_resources(output)[(b'proxy',2078)],payload)
            finally:
                profile.cleanup(owned)

    def test_lod_redirect_is_preserved_with_exact_payload(self):
        with tempfile.TemporaryDirectory() as temporary:
            root=Path(temporary);source=root/'source';source.mkdir()
            payload=b'geometry\n'
            (source/'proxy.lod').write_bytes(payload)
            (source/'geometry.mdl').write_bytes(b'model payload')
            output=root/'parts.hak'
            module.pack_hak(source,output,os.environ.get('SWLOR_NWN_TOOLS'))
            found=archive_resources(output)
            self.assertEqual(found[(b'proxy',2078)],payload)
            self.assertEqual(found[(b'geometry',2002)],b'model payload')


@unittest.skipUnless(sys.platform=='win32','CLI requires Windows')
class CliInputTests(unittest.TestCase):
    def test_pending_marker_substrings_do_not_capture_or_complete(self):
        with tempfile.TemporaryDirectory() as temporary:
            root=Path(temporary);fixture=root/'fixture.mod';fixture.write_bytes(b'fixture')
            current=['']
            frame=Mock()
            frame.save.side_effect=lambda path:path.write_bytes(b'capture')
            def probe(*args,**kwargs):
                kwargs['on_start'](777)
                current[0]='[Tue Oct 13 18:51:14] VISUAL_READY_PENDING'
                self.assertFalse(kwargs['until']())
                frame.save.assert_not_called()
                current[0]+='\n[Tue Oct 13 18:51:15] VISUAL_READY\n[Tue Oct 13 18:51:16] COMPLETE_PENDING'
                self.assertFalse(kwargs['until']())
                frame.save.assert_called_once()
                current[0]+='\n[Tue Oct 13 18:51:17] COMPLETE'
                self.assertTrue(kwargs['until']())
                return ClientRun(0,'',True,True)
            with patch('nwn_visual_check.module.discover_client',return_value=Path('C:/nwmain.exe')), \
                    patch('nwn_visual_check.offline_client.run',side_effect=probe), \
                    patch('nwn_visual_check.profile.log_text',side_effect=lambda _:current[0]), \
                    patch('nwn_visual_check.native_frames.NativeFrames',return_value=frame):
                main(['--module',str(fixture),'--output',str(root/'evidence'),'--capture','VISUAL_READY=close','--complete-marker','COMPLETE'])
            manifest=json.loads((root/'evidence/manifest.json').read_text())
            self.assertTrue(manifest['success'])
            self.assertTrue(manifest['profile_removed'])

    def test_requested_missing_empty_or_file_hak_directory_fails_before_allocation(self):
        with tempfile.TemporaryDirectory() as temporary:
            root=Path(temporary)
            empty=root/'empty';empty.mkdir()
            file=root/'file';file.write_bytes(b'not a directory')
            for hak_dir in (root/'missing',empty,file):
                with self.subTest(hak_dir=hak_dir), \
                        patch('nwn_visual_check.profile.create_profile') as create, \
                        patch('nwn_visual_check.offline_client.run') as run:
                    with self.assertRaises((NotADirectoryError,ValueError)):
                        main(['--module',str(root/'fixture.mod'),'--hak-dir',str(hak_dir),'--output',str(root/'evidence'),'--capture','READY=close'])
                    create.assert_not_called()
                    run.assert_not_called()
                    self.assertFalse((root/'evidence').exists())

    def test_requested_valid_hak_is_copied_and_recorded_before_launch(self):
        with tempfile.TemporaryDirectory() as temporary:
            root=Path(temporary)
            haks=root/'haks';haks.mkdir()
            hak=haks/'current.hak';hak.write_bytes(b'current archive')
            fixture=root/'fixture.mod';fixture.write_bytes(b'fixture')
            def probe(*args,**kwargs):
                self.assertEqual((kwargs['profile']/'hak/current.hak').read_bytes(),hak.read_bytes())
                raise RuntimeError('Staging inspected')
            with patch('nwn_visual_check.module.discover_client',return_value=Path('C:/nwmain.exe')), \
                    patch('nwn_visual_check.offline_client.run',side_effect=probe):
                with self.assertRaisesRegex(RuntimeError,'Staging inspected'):
                    main(['--module',str(fixture),'--hak-dir',str(haks),'--output',str(root/'evidence'),'--capture','READY=close'])
            manifest=json.loads((root/'evidence/manifest.json').read_text())
            self.assertIn(str(hak.resolve()),manifest['inputs'])
            self.assertTrue(manifest['profile_removed'])
            self.assertFalse(Path(manifest['profile']).exists())


class EvidenceCleanupTests(unittest.TestCase):
    @unittest.skipUnless(sys.platform=='win32','Fresh-process cleanup requires Windows')
    def test_failed_profile_removal_recovers_in_a_fresh_python_process(self):
        owned=profile.create_profile()
        (owned/'hak/copied.hak').write_bytes(b'copied input')
        rmtree=profile.shutil.rmtree
        def scanner_lock(path,*args,**kwargs):
            if Path(path)==owned/'hak':
                raise OSError('Transient HAK scanner lock')
            return rmtree(path,*args,**kwargs)
        with tempfile.TemporaryDirectory() as temporary:
            root=Path(temporary);fixture=root/'fixture.mod';fixture.write_bytes(b'fixture')
            try:
                with patch('nwn_visual_check.module.discover_client',return_value=Path('C:/nwmain.exe')), \
                        patch('nwn_visual_check.profile.create_profile',return_value=owned), \
                        patch('nwn_visual_check.offline_client.run',side_effect=RuntimeError('Client probe failed')), \
                        patch.object(profile.shutil,'rmtree',scanner_lock):
                    with self.assertRaises(ExceptionGroup):
                        main(['--module',str(fixture),'--output',str(root/'evidence'),'--capture','READY=close'])
                profile.validate_owned(owned)
                self.assertEqual(len(cleanup_state.pending_profiles()),1)
                manifest=json.loads((root/'evidence/manifest.json').read_text())
                self.assertFalse(manifest['profile_removed'])
                tools=Path(__file__).resolve().parents[1]
                records=cleanup_state.state_root()
                code="import sys;from pathlib import Path;sys.path.insert(0,"+repr(str(tools))+");from nwn_visual_check import cleanup_state,offline_client;cleanup_state.state_root=lambda:Path("+repr(str(records))+");offline_client.retry_retained_processes()"
                subprocess.run([sys.executable,'-B','-c',code],check=True,capture_output=True,text=True,timeout=20,creationflags=subprocess.CREATE_NO_WINDOW)
                self.assertFalse(owned.exists())
                self.assertEqual(cleanup_state.pending_profiles(),[])
            finally:
                if owned.exists():profile.cleanup(owned)
                offline_client.retry_retained_processes()

    @unittest.skipUnless(sys.platform=='win32','CLI requires Windows')
    def test_cli_final_retry_cleans_retained_profile_before_returning_failure(self):
        owned=profile.create_profile()
        kernel=Mock();kernel.WaitForSingleObject.return_value=0;kernel.CloseHandle.return_value=True
        process=SimpleNamespace(hProcess=113,hThread=114)
        job=Mock();desktop=Mock();pid=0x7ffffffc

        def write_shutdown_diagnostic():
            log = owned / 'logs/nwengineLog1.txt'
            log.parent.mkdir(exist_ok=True)
            log.write_text('diagnostic written during shutdown')

        job.close.side_effect = write_shutdown_diagnostic

        def failed_shutdown(*args,**kwargs):
            offline_client._retained_processes[pid]=(kernel,process,job,desktop,owned)
            (owned/'isolation.json').write_text(json.dumps({'pid':pid,'process_exited':False,'process_control_retained':True}))
            raise RuntimeError('Initial shutdown unconfirmed')
        with tempfile.TemporaryDirectory() as temporary:
            root=Path(temporary);fixture=root/'fixture.mod';fixture.write_bytes(b'fixture')
            try:
                with patch('nwn_visual_check.module.discover_client',return_value=Path('C:/nwmain.exe')), \
                        patch('nwn_visual_check.profile.create_profile',return_value=owned), \
                        patch('nwn_visual_check.offline_client.run',side_effect=failed_shutdown):
                    with self.assertRaisesRegex(RuntimeError,'Initial shutdown unconfirmed'):
                        main(['--module',str(fixture),'--output',str(root/'evidence'),'--capture','READY=close'])
                self.assertNotIn(pid,offline_client._retained_processes)
                self.assertFalse(owned.exists())
                self.assertEqual(kernel.CloseHandle.call_count,2)
                self.assertEqual((root/'evidence/nwengineLog1.txt').read_text(),
                                 'diagnostic written during shutdown')
                manifest=json.loads((root/'evidence/manifest.json').read_text())
                self.assertFalse(manifest['success'])
                self.assertTrue(manifest['profile_removed'])
                isolation=json.loads((root/'evidence/isolation.json').read_text())
                self.assertTrue(isolation['process_exited'])
                self.assertFalse(isolation['process_control_retained'])
                self.assertTrue(isolation['shutdown_retried'])
                self.assertTrue(manifest['shutdown_retry']['process_exited'])
            finally:
                offline_client._retained_processes.pop(pid,None)
                if owned.exists():profile.cleanup(owned)

    @unittest.skipUnless(sys.platform == 'win32', 'CLI requires Windows')
    def test_evidence_write_failure_still_removes_owned_profile(self):
        owned = profile.create_profile()
        write_text = Path.write_text
        def fail_log(path, *args, **kwargs):
            if path.name == 'client.log':
                raise OSError('Evidence storage failed')
            return write_text(path, *args, **kwargs)
        with tempfile.TemporaryDirectory() as temporary:
            root=Path(temporary)
            fixture=root/'fixture.mod';fixture.write_bytes(b'fixture')
            try:
                with patch('nwn_visual_check.module.discover_client',return_value=Path('C:/nwmain.exe')), \
                        patch('nwn_visual_check.profile.create_profile',return_value=owned), \
                        patch('nwn_visual_check.offline_client.run',return_value=ClientRun(0,'',True,False)), \
                        patch.object(Path,'write_text',fail_log):
                    with self.assertRaises(ExceptionGroup) as raised:
                        main(['--module',str(fixture),'--output',str(root/'evidence'),'--capture','READY=close'])
                self.assertTrue(any(isinstance(error,RuntimeError) and 'before required evidence' in str(error) for error in raised.exception.exceptions))
                self.assertTrue(any(isinstance(error,OSError) and str(error)=='Evidence storage failed' for error in raised.exception.exceptions))
                self.assertFalse(owned.exists())
                manifest=json.loads((root/'evidence/manifest.json').read_text())
                self.assertFalse(manifest['success'])
                self.assertTrue(manifest['profile_removed'])
                self.assertEqual(manifest['evidence_failure'],'Evidence storage failed')
            finally:
                if owned.exists():profile.cleanup(owned)

    @unittest.skipUnless(sys.platform == 'win32', 'CLI requires Windows')
    def test_engine_log_copy_failure_keeps_original_and_reports_recovery_path(self):
        owned = profile.create_profile()
        engine_log = owned / 'logs/nwengineLog1.txt'
        engine_log.parent.mkdir(exist_ok=True)
        engine_log.write_text('original diagnostic')
        (owned / 'hak/staged.hak').write_bytes(b'disposable staged asset')
        copy_input = profile.copy_input

        def fail_engine_log(source, target):
            if source == engine_log:
                raise OSError('Engine log copy failed')
            return copy_input(source, target)

        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            fixture = root / 'fixture.mod'
            fixture.write_bytes(b'fixture')
            output = root / 'evidence'
            try:
                with tempfile.TemporaryDirectory() as journal, \
                        patch.object(cleanup_state, 'state_root', return_value=Path(journal)), \
                        patch('nwn_visual_check.module.discover_client', return_value=Path('C:/nwmain.exe')), \
                        patch('nwn_visual_check.profile.create_profile', return_value=owned), \
                        patch('nwn_visual_check.offline_client.run', return_value=ClientRun(0, '', True, False)), \
                        patch('nwn_visual_check.profile.copy_input', side_effect=fail_engine_log):
                    with self.assertRaises(ExceptionGroup):
                        main(['--module', str(fixture), '--output', str(output), '--capture', 'READY=close'])
                    self.assertEqual(len(cleanup_state.pending_profiles()), 1)
                    self.assertFalse((owned / 'hak').exists())
                    offline_client.retry_retained_processes()
                    self.assertEqual(len(cleanup_state.pending_profiles()), 1)
                    self.assertEqual(engine_log.read_text(), 'original diagnostic')
                    (owned / profile.ENGINE_LOG_RECOVERY).unlink()
                    offline_client.retry_retained_processes()
                    self.assertEqual(cleanup_state.pending_profiles(), [])
                    self.assertFalse(owned.exists())
                manifest = json.loads((output / 'manifest.json').read_text())
                self.assertEqual(manifest['engine_log_copy_failure'], 'Engine log copy failed')
                self.assertEqual(manifest['retained_engine_log_profile'], str(owned))
                self.assertFalse(manifest['profile_removed'])
            finally:
                if owned.exists():
                    profile.cleanup(owned)

    @unittest.skipUnless(sys.platform == 'win32', 'CLI requires Windows')
    def test_engine_log_copy_and_marker_failures_keep_persistent_preservation_intent(self):
        owned = profile.create_profile()
        engine = owned / 'logs/nwengineLog1.txt'
        engine.parent.mkdir()
        engine.write_text('sole diagnostic copy')
        (owned / 'hak/staged.hak').write_bytes(b'staged asset')
        original_copy, original_touch = profile.copy_input, Path.touch

        def fail_copy(source, target):
            if source == engine:
                raise OSError('Copy failed')
            return original_copy(source, target)

        def fail_marker(path, *args, **kwargs):
            if path == owned / profile.ENGINE_LOG_RECOVERY:
                raise OSError('Marker write failed')
            return original_touch(path, *args, **kwargs)

        try:
            with tempfile.TemporaryDirectory() as temporary, tempfile.TemporaryDirectory() as journal, \
                    patch.object(cleanup_state, 'state_root', return_value=Path(journal)):
                fixture = Path(temporary) / 'fixture.mod'
                fixture.write_bytes(b'fixture')
                with patch('nwn_visual_check.module.discover_client', return_value=Path('C:/nwmain.exe')), \
                        patch('nwn_visual_check.profile.create_profile', return_value=owned), \
                        patch('nwn_visual_check.offline_client.run', return_value=ClientRun(0, '', True, False)), \
                        patch('nwn_visual_check.profile.copy_input', side_effect=fail_copy), \
                        patch.object(Path, 'touch', fail_marker):
                    with self.assertRaises(ExceptionGroup):
                        main(['--module', str(fixture), '--output', str(Path(temporary) / 'evidence'), '--capture', 'READY=close'])
                    record = cleanup_state.pending_profiles()[0]
                    self.assertTrue(record['engine_log_marker_pending'])
                    with self.assertRaises(OSError):
                        cleanup_state.remove_owned_profile(owned)
                    with self.assertRaises(OSError):
                        cleanup_state.recover_profile(record)
                    self.assertEqual(engine.read_text(), 'sole diagnostic copy')
                    self.assertEqual(len(cleanup_state.pending_profiles()), 1)
                offline_client.retry_retained_processes()
                self.assertEqual(engine.read_text(), 'sole diagnostic copy')
                self.assertFalse((owned / 'hak').exists())
                self.assertNotIn('engine_log_marker_pending', cleanup_state.pending_profiles()[0])
                (owned / profile.ENGINE_LOG_RECOVERY).unlink()
                offline_client.retry_retained_processes()
                self.assertFalse(owned.exists())
                self.assertEqual(cleanup_state.pending_profiles(), [])
        finally:
            if owned.exists():
                profile.cleanup(owned)

    def test_engine_log_recovery_keeps_journal_when_transient_cleanup_fails(self):
        owned = profile.create_profile()
        engine = owned / 'logs/nwengineLog1.txt'
        engine.parent.mkdir()
        engine.write_text('diagnostic evidence')
        (owned / profile.ENGINE_LOG_RECOVERY).touch()
        (owned / 'hak/staged.hak').write_bytes(b'staged asset')
        try:
            with tempfile.TemporaryDirectory() as journal, \
                    patch.object(cleanup_state, 'state_root', return_value=Path(journal)):
                with patch.object(profile.shutil, 'rmtree', side_effect=OSError('Locked input')):
                    with self.assertRaises(OSError):
                        cleanup_state.remove_owned_profile(owned)
                self.assertEqual(len(cleanup_state.pending_profiles()), 1)
                record = cleanup_state.pending_profiles()[0]
                with patch.object(profile.shutil, 'rmtree', side_effect=OSError('Still locked')):
                    with self.assertRaises(OSError):
                        cleanup_state.recover_profile(record)
                self.assertEqual(len(cleanup_state.pending_profiles()), 1)
                cleanup_state.recover_profile(record)
                self.assertFalse((owned / 'hak').exists())
                self.assertEqual(engine.read_text(), 'diagnostic evidence')
                self.assertEqual(len(cleanup_state.pending_profiles()), 1)
                (owned / profile.ENGINE_LOG_RECOVERY).unlink()
                cleanup_state.recover_profile(record)
                self.assertFalse(owned.exists())
                self.assertEqual(cleanup_state.pending_profiles(), [])
        finally:
            if owned.exists():
                profile.cleanup(owned)

    @unittest.skipUnless(sys.platform == 'win32', 'CLI requires Windows')
    def test_retained_process_profile_is_preserved_without_isolation_file(self):
        owned=profile.create_profile()
        sentinel=0x7ffffffe
        offline_client._retained_processes[sentinel]=(None,None,None,None,owned)
        with tempfile.TemporaryDirectory() as temporary:
            root=Path(temporary);fixture=root/'fixture.mod';fixture.write_bytes(b'fixture')
            try:
                with patch('nwn_visual_check.module.discover_client',return_value=Path('C:/nwmain.exe')), \
                        patch('nwn_visual_check.profile.create_profile',return_value=owned), \
                        patch('nwn_visual_check.offline_client.run',side_effect=RuntimeError('Shutdown unconfirmed')):
                    with self.assertRaises(ExceptionGroup):
                        main(['--module',str(fixture),'--output',str(root/'evidence'),'--capture','READY=close'])
                self.assertTrue(owned.exists())
                self.assertFalse((owned/'isolation.json').exists())
                manifest=json.loads((root/'evidence/manifest.json').read_text())
                self.assertFalse(manifest['success'])
                self.assertFalse(manifest['profile_removed'])
                self.assertIn('preserve profile',manifest['cleanup_failure'])
            finally:
                del offline_client._retained_processes[sentinel]
                profile.cleanup(owned)


@unittest.skipUnless(sys.platform=='win32' and os.environ.get('SWLOR_NATIVE_ISOLATION_TESTS')=='1','Set SWLOR_NATIVE_ISOLATION_TESTS=1 for actual Windows probes')
class WindowsIsolationTests(unittest.TestCase):
    def setUp(self):self.owned=profile.create_profile()
    def tearDown(self):profile.cleanup(self.owned)

    def command(self,code):
        return [str(Path(os.environ['SystemRoot'])/'System32/WindowsPowerShell/v1.0/powershell.exe'),'-NoProfile','-NonInteractive','-Command',code]

    def evidence(self):return json.loads((self.owned/'isolation.json').read_text())

    def test_callback_failure_stops_owned_process_and_releases_desktop_and_acl(self):
        def fail(_):raise RuntimeError('Capture failed')
        with self.assertRaisesRegex(RuntimeError,'Capture failed'):
            offline_client.run(self.command('Start-Sleep -Seconds 20'),profile=self.owned,cwd=self.owned,timeout=5,on_start=fail)
        evidence=self.evidence()
        self.assertTrue(evidence['process_exited'])
        self.assertIsNone(private_desktop.process_desktop(evidence['pid']))
        permissions=subprocess.run(['icacls',str(self.owned)],check=True,capture_output=True,text=True).stdout
        self.assertNotIn(evidence['appcontainer_sid'],permissions)

    def test_resume_failure_stops_suspended_child_without_capture_timeout(self):
        with patch.object(offline_client,'_resume_thread',side_effect=OSError('Simulated ResumeThread failure')):
            with self.assertRaisesRegex(OSError,'ResumeThread failure'):
                offline_client.run(self.command('Start-Sleep -Seconds 20'),profile=self.owned,cwd=self.owned,timeout=5)
        evidence=self.evidence()
        self.assertTrue(evidence['process_exited'])
        self.assertNotIn('pid',evidence)
        self.assertFalse(evidence['timed_out'])

    def test_readonly_process_probe_detects_current_and_missing_pid(self):
        self.assertTrue(cleanup_state.process_is_running(os.getpid()))
        self.assertFalse(cleanup_state.process_is_running(0x7fffffff))

    def test_timeout_stops_owned_process(self):
        with self.assertRaises(subprocess.TimeoutExpired):
            offline_client.run(self.command('Start-Sleep -Seconds 20'),profile=self.owned,cwd=self.owned,timeout=1)
        self.assertTrue(self.evidence()['timed_out'])
        self.assertTrue(self.evidence()['process_exited'])

    def test_acl_failure_preserves_original_error_and_still_deletes_container_and_writes_evidence(self):
        run = subprocess.run
        def fail_revocation(command, *args, **kwargs):
            result = run(command,*args,**kwargs)
            if '/remove:g' in command:
                raise subprocess.CalledProcessError(1,command,stderr=b'Simulated revoke failure')
            return result
        def failed_capture(_):
            raise RuntimeError('Capture failed')
        with patch.object(offline_client.subprocess,'run',fail_revocation), \
                patch.object(offline_client,'_delete_appcontainer_profile',wraps=offline_client._delete_appcontainer_profile) as delete:
            with self.assertRaises(ExceptionGroup) as raised:
                offline_client.run(self.command('Start-Sleep -Seconds 20'),profile=self.owned,cwd=self.owned,timeout=5,on_start=failed_capture)
        delete.assert_called_once()
        self.assertTrue(any(isinstance(error,RuntimeError) and str(error)=='Capture failed' for error in raised.exception.exceptions))
        self.assertTrue(any(isinstance(error,subprocess.CalledProcessError) for error in raised.exception.exceptions))
        evidence=self.evidence()
        self.assertTrue(evidence['process_exited'])
        self.assertEqual(evidence['failure'],'Capture failed')
        self.assertEqual([error['step'] for error in evidence['cleanup_errors']],['revoke profile ACL'])
        self.assertIsNone(private_desktop.process_desktop(evidence['pid']))

    def test_container_delete_failure_does_not_skip_isolation_evidence(self):
        delete=offline_client._delete_appcontainer_profile
        calls=[]
        def fail_once(userenv,name):
            calls.append(name)
            if len(calls)==1:
                raise OSError('Simulated container deletion failure')
            delete(userenv,name)
        try:
            with patch.object(offline_client,'_delete_appcontainer_profile',fail_once):
                with self.assertRaises(ExceptionGroup):
                    offline_client.run(self.command("Write-Output 'finished'"),profile=self.owned,cwd=self.owned,timeout=10)
                evidence=self.evidence()
                self.assertTrue(evidence['process_exited'])
                self.assertEqual([error['step'] for error in evidence['cleanup_errors']],['delete AppContainer profile'])
                self.assertIsNone(private_desktop.process_desktop(evidence['pid']))
                self.assertIn(evidence['profile_name'],offline_client._retained_containers)
                offline_client.retry_retained_processes()
                self.assertNotIn(evidence['profile_name'],offline_client._retained_containers)
                self.assertEqual(calls,[evidence['profile_name']]*2)
        finally:
            offline_client.retry_retained_processes()

    def test_failed_container_deletion_is_recovered_by_a_fresh_python_process(self):
        try:
            with patch.object(offline_client,'_delete_appcontainer_profile',side_effect=OSError('Repeated deletion refusal')):
                with self.assertRaises(ExceptionGroup):
                    offline_client.run(self.command("Write-Output 'finished'"),profile=self.owned,cwd=self.owned,timeout=10)
                with patch.object(offline_client.time,'sleep'):
                    with self.assertRaises(ExceptionGroup):
                        offline_client.retry_cleanup_before_exit()
            name=self.evidence()['profile_name']
            self.assertIn(name,cleanup_state.pending_containers())
            offline_client._retained_containers.clear()  # Simulate the original CLI exiting.
            tools=Path(__file__).resolve().parents[1]
            records=cleanup_state.state_root()
            code="import sys;from pathlib import Path;sys.path.insert(0,"+repr(str(tools))+");from nwn_visual_check import cleanup_state,offline_client;cleanup_state.state_root=lambda:Path("+repr(str(records))+");offline_client.retry_retained_processes()"
            subprocess.run([sys.executable,'-B','-c',code],check=True,capture_output=True,text=True,timeout=20,creationflags=subprocess.CREATE_NO_WINDOW)
            self.assertEqual(cleanup_state.pending_containers(),[])
        finally:
            offline_client.retry_retained_processes()

    def test_partial_acl_grant_failure_is_rolled_back(self):
        run = subprocess.run
        def fail_grant(command, *args, **kwargs):
            result = run(command,*args,**kwargs)
            if '/grant' in command:
                raise subprocess.CalledProcessError(1,command,stderr=b'Simulated partial grant')
            return result
        with patch.object(offline_client.subprocess,'run',fail_grant), \
                patch.object(offline_client,'_delete_appcontainer_profile',wraps=offline_client._delete_appcontainer_profile) as delete:
            with self.assertRaises(subprocess.CalledProcessError):
                offline_client.run(self.command("Write-Output 'not started'"),profile=self.owned,cwd=self.owned,timeout=10)
        delete.assert_called_once()
        evidence=self.evidence()
        self.assertNotIn('pid',evidence)
        permissions=subprocess.run(['icacls',str(self.owned)],check=True,capture_output=True,text=True).stdout
        self.assertNotIn(evidence['appcontainer_sid'],permissions)

    def test_failed_process_termination_uses_job_and_confirms_exit(self):
        with patch.object(offline_client,'_terminate_process',return_value=False):
            result=offline_client.run(self.command('Start-Sleep -Seconds 20'),profile=self.owned,cwd=self.owned,timeout=5,until=lambda:True)
        self.assertTrue(result.stopped)
        evidence=self.evidence()
        self.assertTrue(evidence['job_assigned_at_creation'])
        self.assertTrue(evidence['job_kill_on_close'])
        self.assertTrue(evidence['process_exited'])
        self.assertEqual(evidence['termination_fallback'],'job')

    def test_failed_process_and_job_termination_use_kill_on_close(self):
        with patch.object(offline_client,'_terminate_process',return_value=False), \
                patch.object(ProcessJob,'terminate',side_effect=OSError('Simulated job termination refusal')):
            result=offline_client.run(self.command('Start-Sleep -Seconds 20'),profile=self.owned,cwd=self.owned,timeout=5,until=lambda:True)
        self.assertTrue(result.stopped)
        evidence=self.evidence()
        self.assertTrue(evidence['process_exited'])
        self.assertEqual(evidence['termination_fallback'],'kill-on-close')
        self.assertFalse(offline_client._retained_processes)

    def test_unrelated_inheritable_file_handle_does_not_reach_isolated_child(self):
        import msvcrt
        marker='unrelated-parent-handle-content'
        with tempfile.TemporaryDirectory() as temporary:
            source=Path(temporary)/'parent-only.txt';source.write_text(marker)
            with source.open('rb',buffering=0) as stream:
                os.set_inheritable(stream.fileno(),True)
                handle=msvcrt.get_osfhandle(stream.fileno())
                code=f"$h=[Microsoft.Win32.SafeHandles.SafeFileHandle]::new([IntPtr]::new({handle}),$false);try{{$s=[IO.FileStream]::new($h,[IO.FileAccess]::Read);$b=New-Object byte[] 128;$n=$s.Read($b,0,$b.Length);Write-Output ([Text.Encoding]::UTF8.GetString($b,0,$n));$s.Dispose()}}catch{{Write-Output 'handle denied'}};$h.Dispose();Write-Output 'finished'"
                command=self.command(code)
                control=subprocess.run(command,check=True,capture_output=True,text=True,timeout=20,close_fds=False,creationflags=subprocess.CREATE_NO_WINDOW)
                self.assertIn(marker,control.stdout)
                stream.seek(0)
                result=offline_client.run(command,profile=self.owned,cwd=self.owned,timeout=20)
                self.assertNotIn(marker,result.output)
                self.assertIn('finished',result.output)
        self.assertEqual(self.evidence()['inherited_handles'],'stdin and combined stdout/stderr only')

    def test_zero_capability_process_cannot_reach_verified_loopback_receiver(self):
        with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as receiver:
            receiver.bind(('127.0.0.1',0));port=receiver.getsockname()[1]
            code=f"$s=[Net.Sockets.UdpClient]::new();$b=[Text.Encoding]::UTF8.GetBytes('probe');try{{[void]$s.Send($b,$b.Length,'127.0.0.1',{port})}}catch{{Write-Output 'denied'}};$s.Dispose();Write-Output 'finished'"
            command=self.command(code)
            subprocess.run(command,check=True,capture_output=True,timeout=20)
            receiver.settimeout(3)
            self.assertEqual(receiver.recvfrom(128)[0],b'probe')
            result=offline_client.run(command,profile=self.owned,cwd=self.owned,timeout=20)
            self.assertIn('finished',result.output)
            with self.assertRaises(socket.timeout):receiver.recvfrom(128)
        evidence=self.evidence()
        self.assertEqual(evidence['token_capability_count'],0)
        self.assertTrue(evidence['token_is_appcontainer'])
        self.assertFalse(evidence['loopback_exemption'])
        self.assertFalse(evidence['desktop_switched'])
        self.assertTrue(evidence['process_exited'])


if __name__=='__main__':unittest.main()
