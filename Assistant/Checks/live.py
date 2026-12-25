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
