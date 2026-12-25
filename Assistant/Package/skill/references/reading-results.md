# What a result means

- **Reactions** are the force of the structure on the support: a load down gives a negative Rz, uplift a positive one. `reaction_transfer` takes care of the direction; do not turn it again.
- **Member forces** are in the local axes of the member: Nx along it (tension is positive), Vz and My are bending about the strong axis of an upright section, Vy and Mz about the weak one. AxisVM's sign: a beam on two supports with a load down has a **negative** My in the middle, a cantilever a positive one at its support. Tell the person which side is in tension; many expect the other sign.
- **Surface forces** are per metre and in the local axes of the domain: mx is the moment that bends strips along local x. The local x of a domain is not always global X.
- **Connection loads** (global by default) are what the member puts on the joint. Each row is one combination: its six values act together.
- **Stresses** N/mm2, **displacements** mm, rotations mrad, strains per mille.
- **max / min** over cases gives the case next to it. The minimum matters as much as the maximum: uplift, hogging, compression.
- A load combination marked not converged, or below its full load, is not a result to design with.
- Timber: AxisVM's linear displacements INCLUDE creep: it calculates with E/(1 + kdef), for every load case. With kdef 0.8 they are 1.8 times the instantaneous ones. Do not compare them with an instantaneous limit; `timber_sls` separates the two.
- Values near a point support or a corner of a slab grow with a finer mesh: do not report the peak as the design value.
