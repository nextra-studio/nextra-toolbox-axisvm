"""Makes a joist table: %APPDATA%\\NextraToolbox\\data\\joists.csv, one row per I-joist with everything the tools
"I-joist section" and "I-joist check" need. The toolbox brings this table (Data/joists-fji.csv); a file on the PC takes its place.
Usage: python scripts/Import-JoistTable.py --calc <nextra.calc folder> [--eta <ETA-02/0026 as pdf>]   (--eta adds the studs, needs PyMuPDF)"""
import argparse, csv, os, re

COLUMNS = ("name family b_f_mm h_f_mm h_mm b_w_mm weight_kg_m A_F_mm2 A_W_mm2 E_mean_MPa E_05_MPa f_m_MPa f_t_MPa f_c_MPa f_wm_MPa f_v_MPa f_vp_MPa E_w_MPa G_w_MPa "
           "M_k_kNm EI_kNm2 V_k_kN GA_kN GIt_kNm2 Mt_k_kNm EIz_f_kNm2 GAQ_f_kN N_ck_f_kN EA_f_kN Mz_k_f_kNm "
           "R_end_45 R_end_45_s R_end_89 R_end_89_s R_int_75 R_int_75_s R_int_89 R_int_89_s R_int_135 R_int_135_s source").split()
JOIST = dict(E_mean_MPa=13800, E_05_MPa=11600, f_m_MPa=38.4, f_t_MPa=28, f_c_MPa=28, f_wm_MPa=7.0, f_v_MPa=7.6, f_vp_MPa=2.4, E_w_MPa=3000, G_w_MPa=1800)   # Table 2-1, read again below
STUD = dict(E_mean_MPa=9600, E_05_MPa=8000, f_m_MPa=32, f_t_MPa=22, f_c_MPa=22, f_wm_MPa=7.0, f_v_MPa=6.8, f_vp_MPa=1.0, E_w_MPa=3000, G_w_MPa=1080)

a = argparse.ArgumentParser(); a.add_argument('--calc', required=True); a.add_argument('--eta'); a.add_argument('--materials', help='a CSV with timber and boards, for own joists'); a.add_argument('--out', default=os.path.join(os.environ['APPDATA'], 'NextraToolbox', 'data', 'joists.csv')); a = a.parse_args()
read = lambda n: list(csv.DictReader(open(os.path.join(a.calc, 'data', 'timber', n), encoding='utf-8')))
base = 'finnjoist_ETA02-0026'; mats = {m['role']: m for m in read(base + '_materials.csv')}
for key, role, col in (('E_mean_MPa', 'flange', 'E_0_mean_MPa'), ('E_05_MPa', 'flange', 'E_0_05_MPa'), ('f_m_MPa', 'flange', 'f_m_k_MPa'), ('f_v_MPa', 'web', 'f_v_0_k_MPa'), ('f_vp_MPa', 'web', 'f_v_90_k_MPa')):
    assert float(mats[role][col]) == JOIST[key], (key, mats[role][col])
flange = {(float(f['b_f_mm']), float(f['h_f_mm'])): f for f in read(base + '_flange.csv')}; rows = []
for j in read(base + '.csv'):
    f = flange.get((float(j['b_f_mm']), float(j['h_f_mm'])), {}); g = lambda k: f.get(k, '')
    rows.append(dict(JOIST, name=j['id'], family='Finnjoist', b_f_mm=j['b_f_mm'], h_f_mm=j['h_f_mm'], h_mm=j['h_mm'], b_w_mm=j['b_w_mm'], weight_kg_m=j['weight_kg_m'], A_F_mm2=j['A_F_mm2'], A_W_mm2=j['A_W_mm2'],
        M_k_kNm=j['M_k_kNm'], EI_kNm2=j['EI_mean_kNm2'], V_k_kN=j['V_k_kN'], GA_kN=j['GA_mean_kN'], GIt_kNm2=j['GI_T_mean_kNm2'], Mt_k_kNm=j['M_T_k_kNm'], EIz_f_kNm2=g('EI_y_flange_kNm2'), GAQ_f_kN=g('EA_Q_mean_z_kN'), N_ck_f_kN=g('F_c_k_x_kN'), EA_f_kN=g('EA_mean_x_kN'), Mz_k_f_kNm=g('M_f_k_y_kNm'),
        **{'R_%s_%d%s' % (w, l, '_s' if s == 'S' else ''): g('R_%s_%d_%s_kN' % (w, l, s)) for w, l in (('end', 45), ('end', 89), ('int', 75), ('int', 89), ('int', 135)) for s in ('NS', 'S')}, source='ETA-02/0026, Tables 2-4a to 2-4d'))
if a.eta:
    import fitz
    d = fitz.open(a.eta); found = 0
    for page in d:
        t = page.get_text()
        if 'Finnstud characteristic values' not in t: continue
        hf = int(re.search(r'values - (\d+)mm flange', t).group(1)); words = t.split()
        for i, w in enumerate(words):
            m = re.fullmatch(r'(\d{3})-(\d{2})', w)
            if not m: continue
            v = [float(x.replace(',', '.')) for x in words[i + 1:i + 15]]; h, b = float(m.group(1)), float(m.group(2)); found += 1
            rows.append(dict(STUD, name='Finnstud %dx%d-%d' % (b, h, hf), family='Finnstud', b_f_mm=b, h_f_mm=hf, h_mm=h, b_w_mm=9, weight_kg_m=v[0], A_F_mm2=v[1], A_W_mm2=v[2], N_ck_f_kN=v[3], M_k_kNm=v[4], EI_kNm2=round(v[5] * 1000, 3), V_k_kN=v[6], GA_kN=round(v[7] * 1000, 1),
                R_end_45=v[8], R_end_45_s=v[9], R_end_89=v[10], R_end_89_s=v[11], R_int_89=v[12], R_int_89_s=v[13], source='ETA-02/0026, Table 2-4%s' % ('e' if hf == 36 else 'f')))
    assert found == 56, found
os.makedirs(os.path.dirname(a.out), exist_ok=True)
with open(a.out, 'w', encoding='utf-8', newline='') as f: w = csv.DictWriter(f, COLUMNS); w.writeheader(); w.writerows(rows)
print(len(rows), 'joists')
if a.materials: import shutil; shutil.copyfile(a.materials, os.path.join(os.path.dirname(a.out), 'materials.csv')); print('materials copied')
