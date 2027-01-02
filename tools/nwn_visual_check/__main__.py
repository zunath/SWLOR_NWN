"""python -m nwn_visual_check --help (run from tools/, or set PYTHONPATH=tools)."""
from pathlib import Path
import argparse
import ctypes
import hashlib
import json
import re
import sys

from . import module, profile, cleanup_state


def parse_captures(values):
    captures = {}
    for value in values:
        marker, separator, label = value.partition('=')
        if not separator or not marker or any(char in marker for char in '\r\n') or marker != marker.strip() or not re.fullmatch('[a-z][a-z0-9_-]{0,63}', label):
            raise ValueError('Captures use MARKER=label; label must be a safe lowercase filename')
        if marker in captures or label in captures.values():
            raise ValueError('Capture markers and labels must be unique')
        captures[marker] = label
    return captures


def log_records(log):
    """Return complete NWN log payloads, removing only their timestamp prefix."""
    return {re.sub(r'^\[[^\]\r\n]+\][ \t]*','',line,count=1) for line in log.splitlines()}


def digest(path):
    result = hashlib.sha256()
    with path.open('rb') as stream:
        for chunk in iter(lambda:stream.read(1024*1024),b''):
            result.update(chunk)
    return result.hexdigest()


def main(argv=None):
    parser = argparse.ArgumentParser(description='Capture a silent NWN client on an isolated private desktop. Windows 10+ and Python 3.12+ required.')
    inputs = parser.add_mutually_exclusive_group(required=True)
    inputs.add_argument('--module', type=Path, help='Already packed faithful review module')
    inputs.add_argument('--sources', type=Path, help='Flat directory of review GFF JSON, NSS and binary resources')
    parser.add_argument('--client', help='Installed bin/win32/nwmain.exe (or NWN_CLIENT)')
    parser.add_argument('--tools', type=Path, help='Directory containing NWN GFF/ERF/script tools')
    parser.add_argument('--hak-dir', type=Path, help='Current packed HAKs; copied into the owned profile')
    parser.add_argument('--tlk', type=Path, help='Matching custom TLK')
    parser.add_argument('--output', type=Path, required=True, help='New evidence directory outside the repo')
    parser.add_argument('--capture', action='append', required=True, metavar='MARKER=label')
    parser.add_argument('--complete-marker', help='Optional log marker required after all captures')
    parser.add_argument('--timeout', type=float, default=120, help='Client wall-clock limit, at most 600 seconds')
    parser.add_argument('--anisotropic-filtering', type=int, default=1, choices=profile.ANISOTROPIC_FILTERING,
                        help="Client Anisotropic Filtering option, always written to the profile (1, the default, is off)")
    args = parser.parse_args(argv)
    captures = parse_captures(args.capture)
    if args.complete_marker is not None:
        parse_captures([args.complete_marker+'=completion'])
    if sys.platform != 'win32' or sys.version_info < (3,12) or sys.getwindowsversion().major < 10:
        raise RuntimeError('Native verification requires Windows 10+ and Python 3.12+')
    if not 0 < args.timeout <= 600:
        raise ValueError('Timeout must be between 0 and 600 seconds')
    haks=[]
    if args.hak_dir:
        if not args.hak_dir.is_dir():
            raise NotADirectoryError(f'HAK directory does not exist: {args.hak_dir}')
        haks=sorted(path for path in args.hak_dir.glob('*.hak') if path.is_file())
        if not haks:
            raise ValueError(f'HAK directory contains no packed HAKs: {args.hak_dir}')
    from . import offline_client
    from .native_frames import NativeFrames
    from .private_desktop import process_desktop
    client = module.discover_client(args.client)
    output = args.output.resolve()
    repo = Path(__file__).resolve().parents[2]
    if output.is_relative_to(repo):
        raise ValueError('Evidence must be outside the repository')
    output.mkdir(parents=True,exist_ok=False)
    owned = profile.create_profile(args.anisotropic_filtering)
    state = {'pid':None,'frames':None}
    manifest = {'success':False,'client':str(client),'profile':str(owned),'captures':{},'inputs':{},'profile_removed':False,
                'anisotropic_filtering':args.anisotropic_filtering}
    run_error = None
    try:
        for hak in haks:
            profile.copy_input(hak,owned / 'hak' / hak.name)
            manifest['inputs'][str(hak.resolve())] = digest(owned / 'hak' / hak.name)
        if args.tlk:
            profile.copy_input(args.tlk,owned / 'tlk' / args.tlk.name)
            manifest['inputs'][str(args.tlk.resolve())] = digest(owned / 'tlk' / args.tlk.name)
        if args.module:
            fixture = owned / 'modules' / args.module.name
            profile.copy_input(args.module,fixture)
            manifest['inputs'][str(args.module.resolve())] = digest(fixture)
        else:
            fixture = module.build_module(args.sources,owned,client,args.tools)
            manifest['inputs'].update({str(p.resolve()):digest(p) for p in sorted(args.sources.iterdir()) if p.is_file()})
        manifest['module_sha256'] = digest(fixture)
        ctypes.windll.user32.SetProcessDPIAware()

        def started(pid):
            state['pid'] = pid
            manifest['pid'] = pid

        def finished():
            records = log_records(profile.log_text(owned))
            pending = [(marker,label) for marker,label in captures.items() if marker in records and label not in manifest['captures']]
            if len(pending) > 1:
                raise RuntimeError('Multiple uncaptured markers: hold each view until its fresh capture completes')
            for marker,label in pending:
                if state['frames'] is None:
                    state['frames'] = NativeFrames(state['pid'],process_desktop(state['pid']),owned)
                target = output / (label+'.png')
                state['frames'].save(target)
                manifest['captures'][label] = {'marker':marker,'file':target.name,'sha256':digest(target)}
                print('Captured '+label,flush=True)
            return len(manifest['captures']) == len(captures) and (not args.complete_marker or args.complete_marker in records)

        result = offline_client.run([str(client),'-userdirectory',str(owned),'+TestNewModule',fixture.stem],profile=owned,cwd=client.parent,timeout=args.timeout,on_start=started,until=finished)
        if not result.stopped or len(manifest['captures']) != len(captures):
            raise RuntimeError('Client exited before required evidence was captured')
        manifest['success'] = True
    except BaseException as error:
        run_error = error
        manifest['failure'] = str(error)
        raise
    finally:
        final_errors=[]

        def finish(step, action):
            """Preserve the primary failure while attempting every evidence/cleanup step."""
            try:
                action()
            except BaseException as error:
                final_errors.append(error)
                manifest['success']=False
                manifest.setdefault(step,str(error))

        def remove_profile():
            """Do not delete a profile still used by an unconfirmed owned process."""
            if offline_client.has_retained_profile(owned):
                if owned.exists():
                    cleanup_state.retain_profile(owned,offline_client.retained_profile_pid(owned),
                        engine_log_marker_pending='engine_log_recovery_marker_failure' in manifest)
                raise RuntimeError('Owned process control retained; preserve profile for shutdown retry')
            if 'engine_log_copy_failure' in manifest:
                pending = 'engine_log_recovery_marker_failure' in manifest
                cleanup_state.retain_profile(owned, engine_log_marker_pending=pending)
                if not pending:
                    cleanup_state.remove_owned_profile(owned)
                return
            if owned.exists():
                cleanup_state.remove_owned_profile(owned)
            manifest['profile_removed']=True

        def refresh_isolation():
            outcome=offline_client.take_shutdown_outcome(owned)
            if outcome is None:
                return
            manifest['shutdown_retry']=outcome
            target=output/'isolation.json'
            evidence=json.loads(target.read_text(encoding='utf8')) if target.exists() else {}
            evidence.update(outcome)
            target.write_text(json.dumps(evidence,indent=2)+'\n',encoding='utf8')

        if state['frames']:
            finish('capture_cleanup_failure',state['frames'].close)
        # An unconfirmed client can write diagnostics during its shutdown retry.
        finish('shutdown_retry_failure',lambda: offline_client.retry_cleanup_before_exit(preserve_profile=owned))
        finish('evidence_failure',lambda: (output/'client.log').write_text(profile.log_text(owned),encoding='utf8'))
        # Shader and texture failures are written to the engine log, not the
        # NWScript marker log. Preserve it before removing the isolated profile.
        for engine_log in sorted((owned/'logs').glob('nwengineLog*.txt')):
            finish('engine_log_copy_failure',lambda path=engine_log:
                   profile.copy_input(path,output/path.name))
        if (owned/'isolation.json').exists():
            finish('isolation_copy_failure',lambda: profile.copy_input(owned/'isolation.json',output/'isolation.json'))
        if 'engine_log_copy_failure' in manifest or offline_client.has_retained_profile(owned):
            manifest['retained_engine_log_profile'] = str(owned)
            finish('engine_log_recovery_marker_failure',lambda: (owned / profile.ENGINE_LOG_RECOVERY).touch())
        finish('cleanup_failure',remove_profile)
        finish('isolation_refresh_failure',refresh_isolation)
        finish('manifest_failure',lambda: (output/'manifest.json').write_text(json.dumps(manifest,indent=2)+'\n',encoding='utf8'))
        if final_errors:
            errors=([run_error] if run_error is not None else [])+final_errors
            raise BaseExceptionGroup('Client run/evidence/cleanup failed',errors)
    print('Native evidence saved to '+str(output),flush=True)


if __name__ == '__main__':
    main()
