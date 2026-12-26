"""Every tool on the stage model. Each change is compared with the model before and after its undo."""
import os, re

USED = set()


def run(s, stage, check, out):
    def do(tool, **a): USED.add(tool); return s.run(tool, **a)
    def ok(name, tool, *parts, **a):
        err, h = do(tool, **a); check(not err and all(p in h for p in parts), name, h); return h
    def refuses(name, tool, *parts, **a):
        err, h = do(tool, **a); check(err and all(p in h for p in parts), name, h)
    def lines(**a): return do('find', limit=2000, **a)[1]

    # ---- calls at the same time wait for each other
    many = [s.send('tools/call', {'name': 'axt_run', 'arguments': {'tool': t, 'args': g}}) for t, g in [('find', {'what': 'nodes'}), ('results', {'kind': 'line_forces'}), ('find', {'what': 'panels'}), ('results', {})]]
    got = [s.wait(i)['result'] for i in many]; check(not any(g.get('isError') for g in got), 'four calls at once are all answered', [g['content'][0]['text'][:200] for g in got])

    # ---- the model
    h = ok('status: the model, cases and results', 'status', 'Hall.axs', 'members', 'ULS 1', 'linear for'); print(h)
    ok('find: the columns', 'find', '12 lines', 'HEA', direction='vertical', section='HEA200')
    h = ok('find: the free beam at y = 20', 'find', '120x360', min_length_m=5.9, z_m=0); beam = int(re.search(r'\n(\d+) \|', h).group(1))
    ok('find: beams names the ribs too', 'find', 'Not listed: 4 ribs that fit as well (44 lines)', type='beam', z_m=3.6); check('Not listed' not in lines(type='rib'), 'find: ribs alone')
    ok('find: selects', 'find', 'selected in AxisVM now', ids=[beam], select=True); ok('status: shows the selection', 'status', 'lines %d' % beam)
    ok('find: panels, domains, supports, nodes', 'find', '3 panels', what='panels'); ok('find: domains', 'find', '200', what='domains'); ok('find: supports', 'find', '8 supports', what='supports'); ok('find: nodes', 'find', what='nodes', limit=3)
    refuses('find: a line that is not there', 'find', 'does not exist', ids=[9999])

    # ---- results: 6 m, 5 kN/m
    ok('results: what there is', 'results', 'line_forces', 'My', 'ULS 1')
    ok('results: qL2/8', 'results', '22.5', kind='line_forces', case='Live', component='My', ids=[beam])
    ok('results: of the selection', 'results', '22.5', kind='line_forces', case='live', value='my', ids='selected')
    ok('results: envelope says which case', 'results', '33.75', 'ULS 1', kind='line_forces', component='My', ids=[beam])
    ok('results: reactions', 'results', '-15', kind='nodal_reactions', case='Live', component='Rz', show='table')
    refuses('results: an unknown case names the others', 'results', 'Live', 'ULS 1', kind='line_forces', case='Wind X'); refuses('results: no nonlinear results', 'results', 'no nonlinear', kind='line_forces', analysis='nonlinear')
    ok('results: a timber displacement holds the creep, and says so', 'results', '28.3', 'include creep', '1.8', kind='line_displacements', case='Live', component='eZ', ids=[beam])
    ok('properties: of the free beam', 'properties', '120x360', lines=[beam])
    path = os.path.join(out, 'forces.csv')
    if os.path.exists(path): os.remove(path)
    ok('results: csv', 'results', 'Wrote', kind='line_forces', csv=path); refuses('results: a file is not overwritten', 'results', 'exists already', kind='line_forces', csv=path)
    ok('results_to_rhino', 'results_to_rhino', 'Hall.axresults.json', path=os.path.join(out, 'Hall.axlink.json'))
    ok('results: from the file', 'results', '22.5', kind='line_forces', case='Live', component='My', file=os.path.join(out, 'Hall.axresults.json'), ids=[beam])

    # ---- changes, each taken back
    before = lines()
    ok('section_size: dry run', 'section_size', 'Would change 1 line', lines=[beam], depth_mm=400, dry_run=True); check(lines() == before, 'the dry run changed nothing')
    ok('section_size', 'section_size', 'Changed 1 line', lines=[beam], depth_mm=400); check('120x400' in lines(ids=[beam]), 'the beam has its new section', lines(ids=[beam]))
    ok('undo', 'undo', 'One step'); check(lines() == before, 'undo restores the model')
    refuses('section_size: needs a size', 'section_size', 'width_mm', lines=[beam])
    h = lines(section='IPE'); steel = int(re.search(r'\n(\d+) \|', h).group(1))
    ok('section_size: steel stays, and says why', 'section_size', 'Changed 0 lines', 'not a rectangular', lines=[steel], depth_mm=400)

    def panels(): return do('find', what='panels')[1]
    def back(name, was, now):
        do('undo'); check(now() == was, name + ': undo restores it', was + '\n--- now\n' + now())

    # ---- end pins: both ends of the free beam; then its midspan moment has not moved, so look at the ends given
    ok('end_pins: dry run', 'end_pins', 'Would give 2 ends of 1 beam', 'start', 'end', lines=[beam], dry_run=True)
    ok('end_pins: hinges', 'end_pins', 'Gave 2 ends of 1 beam a full hinge', lines=[beam], stiffness_kNm_rad=0)
    ok('end_pins: again, the old ones are made rigid first', 'end_pins', 'Gave 1 end', 'Made rigid first: 2', lines=[beam], at='start', stiffness_kNm_rad=500)
    ok('end_pins: about one axis', 'end_pins', 'about local y only', lines=[beam], about='y', stiffness_kNm_rad=0); do('undo')
    do('undo'); do('undo'); ok('end_pins: undo restores it', 'end_pins', 'Made rigid first: 0', lines=[beam], stiffness_kNm_rad=0); do('undo')

    level = [int(l.split(' |')[0]) for l in lines(z_m=3.6).split('\n') if re.match(r'\d+ \|', l) and 'HEA' not in l and l.count(', 5, 3.6') == 2]
    ok('end_pins: two members on one line are one beam, and it says so', 'end_pins', 'count as ONE beam', lines=level, dry_run=True); check('count as ONE' not in do('end_pins', lines=[beam], dry_run=True)[1], 'end_pins: one member says nothing')

    # ---- load panels
    was, slabs = panels(), do('find', what='domains')[1]; roof = [int(l.split(' |')[0]) for l in was.split('\n')[2:] if '6.6' in l]; flat = [int(l.split(' |')[0]) for l in was.split('\n')[2:] if '6.6' not in l]
    check(len(roof) == 2 and len(flat) == 1, 'the stage has two roof panels and one floor panel', was)
    ok('one_way_panels: dry run', 'one_way_panels', 'Would convert 1 load panel', '0 cannot', panels=flat, dry_run=True); check(panels() == was, 'the dry run changed nothing')
    ok('one_way_panels: converts, the load moves along', 'one_way_panels', 'Made 1 one-way panel', 'Loads moved along: 1', panels=flat); back('one_way_panels', was, panels)
    ok('one_way_panels: with edge strips', 'one_way_panels', 'Made 3 one-way panels', panels=flat, edge_strip_mm=500); back('one_way_panels with strips', was, panels)
    ok('load_panels: merge', 'load_panels', '1 new', operation='merge', panels=roof); check('2 panels' in panels(), 'one panel fewer', panels()); back('merge', was, panels)
    ok('load_panels: panel to domain', 'load_panels', 'New domain numbers', operation='panels_to_domains', panels=flat); check('2 domains' in do('find', what='domains')[1], 'one domain more'); back('panel to domain', slabs, lambda: do('find', what='domains')[1]); check(panels() == was, 'the load panel is back as well', panels())
    ok('load_panels: domain to panel, original kept', 'load_panels', 'New panel numbers', operation='domains_to_panels', domains=[1], keep_original=True); back('domain to panel', was, panels)
    refuses('load_panels: merge needs two', 'load_panels', 'two or more', operation='merge', panels=roof[:1]); refuses('one_way_panels: a panel that is not there', 'one_way_panels', 'Panel 99 does not exist', panels=[99])
    ok('load_panels: split needs a cutting line, and says so', 'load_panels', 'Nothing was changed', operation='split', panels=flat, lines=[beam]); do('undo')

    # ---- the analysis again: undo may drop results
    stage.do('reset'); stage.do('analyse')
    ok('connection_loads: the end of the free beam', 'connection_loads', 'line %d' % beam, '-22.5', lines=[beam], show='all'); ok('connection_loads: governing', 'connection_loads', 'Fz min', 'ULS 1', lines=[beam])
    node = int(re.search(r'\n(\d+) \| 6, 5, 3.6', do('find', what='nodes', z_m=3.6, limit=2000)[1]).group(1)); column = int(re.search(r'\n(\d+) \|[^\n]*\b%d: 6, 5, 3.6' % node, lines(direction='vertical')).group(1))
    ok('connection_loads: says what else meets there', 'connection_loads', 'At node %d also meet lines' % node, 'A slab meets at node %d' % node, lines=[column], nodes=[node])
    refuses('connection_loads: unknown combination', 'connection_loads', 'ULS 1, SLS 1', lines=[beam], combinations=['ULS 9'])
    refuses('timber_sls: load cases without a role are not dropped in silence', 'timber_sls', 'No load case has a role', floor=[beam], vibration='off')
    refuses('timber_sls: variable needs psi', 'timber_sls', 'psi0, psi1, psi2', floor=[beam], permanent=['Dead'], variable=['Live'])
    refuses('timber_sls: unknown load case', 'timber_sls', 'no load case "Deed"', floor=[beam], permanent=['Deed'])
    roles = dict(permanent=['Dead'], variable=['Live'], psi=[0.7, 0.5, 0.3])
    h = ok('timber_sls', 'timber_sls', '1 span', '120x360', '14.782', 'Not counted', 'Snow', floor=[beam], kdef=0.8, vibration='off', **roles)   # 5qL4/384EI = 15.726 mm, times 1 + 0.3*0.8 - 0.3
    ok('timber_sls: the SLS combinations of the model', 'timber_sls', 'SLS 1', floor=[beam], kdef=0.8, vibration='off', loads='sls_combinations', **roles)
    ok('timber_sls: with vibration', 'timber_sls', 'Ec5_2004', floor=[beam], vibration='2004', floor_width_m=5, spacing_m=0.6, permanent_kN_m2=1.2, **roles)

    # ---- the link
    link = os.path.join(out, 'Hall.axlink.json')
    ok('rhino_load: nothing to do', 'rhino_load', '39 unchanged, 0 changed, 0 new, 0 deleted', 'Would make: nothing', file=link, dry_run=True)
    ok('rhino_send: nothing to send, though the mesh cut the slab edges', 'rhino_send', '0 changed, 0 new, 0 deleted', file=link)
    text = open(link, encoding='utf-8-sig').read(); import json; d = json.loads(text)
    moved = [l for l in d['rhino']['lines'] if l['start'][1] == 20.0][0]; moved['attrs']['Ax_Section'] = '300x500'; d['rhino']['sent'] = '2026-12-31T00:00:00.000Z'; open(link, 'w', encoding='utf-8').write(json.dumps(d))
    refuses('rhino_send: Rhino is newer', 'rhino_send', 'rhino_load', file=link)
    ok('rhino_load: only the changed beam', 'rhino_load', '1 changed', 'Loaded', file=link); check('300x500' in lines(section='300x500'), 'the beam has the section from Rhino')
    b2 = int(re.search(r'\n(\d+) \|', lines(section='300x500')).group(1)); do('section_size', lines=[b2], depth_mm=600)
    ok('rhino_send: the change goes back, and nothing else (a panel beside a meshed slab stays Rhino\'s)', 'rhino_send', '1 changed, 0 new, 0 deleted', file=link); check('300x600' in open(link, encoding='utf-8-sig').read(), 'the link file has the new section')
    before3 = panels().split(':')[0]; ok('rhino_load: replace all, after meshing', 'rhino_load', 'Loaded', file=link, how='replace'); check(panels().split(':')[0] == before3, 'no panel is doubled', before3 + ' -> ' + panels())
    refuses('rhino_load: not a model file', 'rhino_load', 'cannot be read', file=path)
    ok('rhino_catalog', 'rhino_catalog', 'materials and', folder=os.path.join(out, 'catalog'))

    # ---- to another model; last, because AxisVM has that one open afterwards
    stage.do('reset'); stage.do('analyse'); target = os.path.join(out, 'Foundation.axs')
    for f in os.listdir(out):
        if f.startswith('Foundation'): os.remove(os.path.join(out, f))
    ok('reaction_transfer: dry run', 'reaction_transfer', 'Live', 'Nothing was written', target=target, supports='all', dry_run=True)
    h = ok('reaction_transfer: new model, a load at every support', 'reaction_transfer', 'Made 20 point loads', 'Foundation.axs open now', target=target, supports='all'); check('could not be found' not in h, 'reaction_transfer: no support is left out', h); ok('status: the other model is open', 'status', 'Foundation.axs')
    stage.do('reset'); refuses('reaction_transfer: does not replace a file', 'reaction_transfer', 'exists already', target=target, supports='all')


def timber(s, stage, check, out):
    """The timber tools, on parts of their own beside the hall."""
    import json
    papers = os.path.join(out, 'papers'); os.makedirs(papers, exist_ok=True); [os.remove(os.path.join(papers, f)) for f in os.listdir(papers)]
    def paper(tool, end, *parts, **a):
        """The same call with a report: the file is there, whole, and made by this version."""
        f = os.path.join(papers, tool + end); h = ok(tool + ': report ' + end, tool, 'Report written', *parts, report=f, **a); data = open(f, 'rb').read() if os.path.exists(f) else b''
        good = data[:5] == b'%PDF-' and len(data) > 20000 if end == '.pdf' else b'0.0.0' not in data and (b'<math' in data if end == '.html' else b'\\begin{flalign*}' in data); check(good, tool + ': the report holds the calculation', '%d bytes' % len(data)); return h
    def do(tool, **a): USED.add(tool); return s.run(tool, **a)
    def ok(name, tool, *parts, **a):
        err, h = do(tool, **a); check(not err and all(p in h for p in parts), name, h); return h
    def refuses(name, tool, *parts, **a):
        err, h = do(tool, **a); check(err and all(p in h for p in parts), name, h)
    def lines(**a): return do('find', limit=2000, **a)[1]
    beam = int(re.search(r'\n(\d+) \|', do('find', section='120x360', min_length_m=5.9, z_m=0)[1]).group(1))
    # ---- timber: two divided beams on supports, an upright and a level sheet, in a file of their own
    stage.do('reset'); stage.do('groups'); t = json.loads(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'stage.axlink.json'), encoding='utf-8-sig').read())['rhino']; n = [0]
    def with_id(x): n[0] += 1; x = json.loads(json.dumps(x)); x['guid'] = x['attrs']['Ax_Guid'] = 'b0000000-0000-0000-0000-%012d' % n[0]; return x
    t['points'] = [with_id({'xyz': [x, y, 3.0], 'attrs': {'Ax_Support': '1e10,1e10,1e10,1e7,0,0'}}) for y in (30.0, 31.0) for x in (0.0, 4.0)]
    t['lines'] = [with_id({'geom': 'line', 'start': [i * 0.5, y, 3.0], 'end': [i * 0.5 + 0.5, y, 3.0], 'attrs': {'Ax_Type': 'Beam', 'Ax_Material': 'GL24h', 'Ax_Section': '120x360', 'Ax_DistLoad': 'LC=Dead; sys=Global; from=ratio:0; to=ratio:1; q1=0,0,-1,0,0,0', 'Ax_DistLoad.1': 'LC=Live; sys=Global; from=ratio:0; to=ratio:1; q1=0,0,-2,0,0,0'}}) for y in (30.0, 31.0) for i in range(8)]
    sheet = {'Ax_FEType': 'Shell', 'Ax_Material': 'GL24h', 'Ax_Thickness': '0.015'}
    t['domains'] = [with_id({'contour': [[0.0, 40.0, 0.0], [2.4, 40.0, 0.0], [2.4, 40.0, 2.5], [0.0, 40.0, 2.5]], 'attrs': dict(sheet)}), with_id({'contour': [[0.0, 50.0, 3.0], [2.4, 50.0, 3.0], [2.4, 51.2, 3.0], [0.0, 51.2, 3.0]], 'attrs': dict(sheet)})]
    timber = os.path.join(out, 'Timber.axlink.json'); open(timber, 'w', encoding='utf-8').write(json.dumps({'link': 1, 'rhino': t}))
    ok('rhino_load: the timber parts beside the hall', 'rhino_load', 'Loaded', file=timber, how='add')
    found = do('find', what='lines', section='120x360', limit=2000)[1]; joists = [int(l.split(' |')[0]) for l in found.split('\n') if re.match(r'\d+ \|', l) and re.search(r': [\d.]+, 3[01], 3 ', l)]; check(len(joists) == 16, 'sixteen pieces of two beams', found)
    walls = do('find', what='domains')[1]; upright, level_ = [int(l.split(' |')[0]) for l in walls.split('\n') if re.match(r'\d+ \|', l)][-2:]
    ok('joist_section: the list', 'joist_section', 'TEST 45x240', 'Nothing was changed'); refuses('joist_section: an unknown joist names the others', 'joist_section', 'TEST 45x240', joist='TEST 45x999', lines=joists)
    ok('joist_section: dry run', 'joist_section', 'Would give TEST 45x240 to 16 lines', joist='TEST 45x240', lines=joists, dry_run=True); ok('joist_section', 'joist_section', 'given to 16 of 16 lines', joist='TEST 45x240', lines=joists[:16])
    stage.do('analyse'); h = ok('joist_check: by the approval', 'joist_check', '2 spans by approval', 'TEST 45x240, by its name', lines=joists, detail=True, method='approval'); print(h)
    m = re.search(r'Bending[^|]*\| [\d.]+ % \| ([\d.]+) /', h); check(m and 8.69 < float(m.group(1)) < 8.7 + 4.35 * 0.25 / 12 + 0.01, 'joist_check: M = q L2 / 8 = 8.7 kNm, at most q h2 / 12 more', h)
    paper('joist_section', '.html', joist='TEST 45x240', lines=joists, dry_run=True); paper('joist_check', '.pdf', '2 spans', lines=joists, report_all=True, method='approval'); refuses('report: an old one is not replaced', 'joist_check', 'already a file', lines=joists, report=os.path.join(papers, 'joist_check.pdf')); refuses('report: no such ending', 'joist_check', '.pdf, .tex or .html', lines=joists, report=os.path.join(papers, 'x.docx'))
    ok('joist_check: by Eurocode', 'joist_check', '2 spans by eurocode', lines=joists, method='eurocode'); refuses('joist_check: no I-joist', 'joist_check', 'No I-joist', lines=[beam]); ok('joist_check: the joist given by name', 'joist_check', 'TEST 45x240, given', 'by eurocode', lines=joists, joist='TEST 45x240')
    h = ok('floor_vibration: what there is', 'floor_vibration', 'no vibration results yet', 'Load case Dead'); refuses('floor_vibration: an unknown load', 'floor_vibration', 'Load case Dead', mass_from='Deed')
    h = ok('floor_vibration: only the two beams', 'floor_vibration', 'The chosen part of the floor at z = 3 m', 'Masses from Dead', 'worst points', 'No self weight load is in these masses', 'give own_weight: true', 'Span 4 m, taken from the model', mass_from='Dead', modes=20, lines=joists); print(h); h = ok('floor_vibration: with own weight', 'floor_vibration', 'worst points', mass_from='Dead', own_weight=True, modes=20, lines=joists); check('self weight' not in h and 'counts twice' not in h, 'no word about the own weight when it is there once', h)
    ok('floor_vibration: again, from the results in the model', 'floor_vibration', 'level', lines=joists, height_m=3, walking_Hz=2); refuses('floor_vibration: lines at another height', 'floor_vibration', 'lie at 3 m', lines=joists, height_m=6)
    paper('floor_vibration', '.tex', '100 % Dead, 20 % Live', mass_loads=['Dead', 'Live: 20'], modes=20, lines=joists); refuses('floor_vibration: an unknown load in mass_loads names the others', 'floor_vibration', 'Dead', mass_loads=['Deed: 100'])
    paper('panel_fasteners', '.html', domains=[level_], fastener='Nail 2.8x65', joist_spacing_mm=600, width_mm=45, depth_mm=220, material='GL24h', dry_run=True)
    ok('panel_fasteners: only the stiffness', 'panel_fasteners', 'Nothing was changed', 'kN/m per m', domains=[level_], fastener='Nail 2.8x65', joist_spacing_mm=600, width_mm=45, depth_mm=220, material='GL24h', dry_run=True)
    h = ok('panel_fasteners: makes joists and connects them', 'panel_fasteners', 'new members', 'edge hinges', domains=[level_], kser_N_mm=1000, edge_spacing_mm=100, inside_spacing_mm=200, joist_spacing_mm=600, width_mm=45, depth_mm=220, material='GL24h'); check('At edges 10000, inside 5000 kN/m per m' in h, 'K / spacing by hand', h); do('undo')
    refuses('panel_fasteners: needs a fastener', 'panel_fasteners', 'Give fastener', domains=[level_], joist_spacing_mm=600, width_mm=45, depth_mm=220, material='GL24h'); refuses('panel_fasteners: an unknown nail names near ones', 'panel_fasteners', 'Nail 2.8x65', domains=[level_], fastener='Nail 2.8x66', joist_spacing_mm=600, width_mm=45, depth_mm=220, material='GL24h')
    ok('wall_brace: only the stiffness', 'wall_brace', '2.4 x 2.5', 'Nothing was changed', domains=[upright], sheet='GL24h', studs='GL24h', fastener='Nail 2.8x65', holddown_kN_mm=10, dry_run=True)
    paper('wall_brace', '.html', domains=[upright], sheet='GL24h', studs='GL24h', fastener='Nail 2.8x65', holddown_fastener='Nail 4x60 ring', holddown_number=12, dry_run=True)
    ok('wall_brace: diagonals, studs, no sheet', 'wall_brace', 'Made 2 diagonals', domains=[upright], sheet='GL24h', studs='GL24h', fastener='Nail 2.8x65', holddown_fastener='Nail 4x60 ring', holddown_number=12, make_studs=True, remove_sheet=True); do('undo')
    own = dict(width1_mm=100, depth1_mm=240, material1='GL24h', width2_mm=140, depth2_mm=320, material2='GL24h', duration='medium_term')
    h = ok('connection_check: bearing with own values', 'connection_check', 'Resting on it', 'Taken:', kind='on_top', V_kN=12, bearing_mm=100, **own); print(h)
    paper('connection_check', '.pdf', kind='hanger', V_kN=8, **own)
    for kind in ['inclined_screws', 'end_grain', 'hanger', 'angles', 'plate_inside', 'tenon', 'step', 'side_by_side', 'along', 'splice', 'splice_plates', 'splice_boards', 'hold_down', 'base']: ok('connection_check: ' + kind, 'connection_check', 'Joint:', 'rule', kind=kind, V_kN=8, N_kN=-8 if kind == 'step' else 5, **own)
    for kind in ['step', 'splice_boards', 'along', 'end_grain', 'inclined_screws', 'on_top', 'side_by_side', 'tenon', 'hanger', 'angles', 'plate_inside']:
        h = ok('connection_check: the sizes given are the sizes taken, ' + kind, 'connection_check', '91', '193', '113', '271', kind=kind, V_kN=1, N_kN=-1 if kind == 'step' else 1, width1_mm=91, depth1_mm=193, material1='C24', width2_mm=113, depth2_mm=271, material2='C24')
        if kind == 'step': check('Depth 271; Width 113' in h, 'the chord of a step joint: width2 is its width, depth2 its depth', h[:900])
    h = ok('connection_check: a strut with screws, pressed and pushed sideways', 'connection_check', '2025, second generation', 'Holding', 'Sideways', kind='step', N_kN=-40, side_kN=1.5, step_depth_mm=45, step_front_mm=250, **own); print(h)
    ok('connection_check: the edition of 2004', 'connection_check', '2004 with A1 and A2', '(8.', kind='side_by_side', V_kN=5, side_kN=1, edition='2004', **own); refuses('connection_check: service class 4 is new', 'connection_check', 'came with the edition of 2025', kind='tenon', V_kN=5, edition='2004', service_class=4, **own)
    ok('connection_check: joists close to each other', 'connection_check', 'Joints in the row 5', kind='hanger', V_kN=5, declared_kN=20, next_joint_mm=600, joints_in_row=5, **own)
    ok('connection_check: a hanger pushed sideways', 'connection_check', 'both directions together', kind='hanger', V_kN=5, side_kN=1, declared_kN=20, declared_side_kN=4, **own)
    h = ok('connection_check: what does not count is said', 'connection_check', 'Not used by this kind of joint: notch_mm', kind='tenon', V_kN=5, notch_mm=20, **own); refuses('connection_check: a fastener that does not fit', 'connection_check', 'is not a fastener for this kind', kind='inclined_screws', V_kN=5, fastener='Bolt M16 8.8', **own)
    refuses('connection_check: needs forces', 'connection_check', 'V_kN', kind='tenon', **own); refuses('connection_check: through bolts need a node', 'connection_check', 'need node', kind='bolts', V_kN=5); refuses('connection_check: steel plates need a node', 'connection_check', 'need node', kind='plates', V_kN=5); refuses('connection_check: butt joints need a node', 'connection_check', 'need node', kind='butt', V_kN=5)
    ends = do('find', what='nodes', z_m=0, limit=2000)[1]; at = int(re.search(r'\n(\d+) \| 0, 20, 0', ends).group(1)); ok('connection_check: at a node, with the forces of the model', 'connection_check', 'Node %d' % at, 'ULS 1', kind='hanger', node=at)
    h = ok('connection_check: steel plates at a node', 'connection_check', 'Member:', 'Plate: worst straight cut', 'runs through', 'One on each side', kind='plates', node=at, plates='outside', plate_steel='S355', steel_mm=12); print(h); refuses('connection_check: one force for many members', 'connection_check', 'leave out V_kN', kind='plates', node=at, V_kN=5)
    ok('timber_sls: boards above and below', 'timber_sls', 'Boards count', 'EI with boards x', floor=[beam], vibration='2025', floor_width_m=5, spacing_m=0.6, permanent_kN_m2=1.2, board_above='GL24h', board_above_mm=20, board_below='GL24h', board_below_mm=12, board_fastener='Screw 4.5x60', board_spacing_mm=150)
    paper('timber_sls', '.pdf', floor=[beam], vibration='2025', floor_width_m=5, spacing_m=0.6, mass_loads=['Dead', 'Live: 10'])
    refuses('timber_sls: a board needs its fastener', 'timber_sls', 'Give board_fastener', floor=[beam], board_above='GL24h', board_above_mm=20)
