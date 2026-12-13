"""
NPC traffic models for FinalProject: the cars, the two-wheelers with their riders and the pedestrian.

Run it from the project root (Blender does not need to be opened):

    /Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup \
        --python Tools/Blender/traffic_models.py -- [--only Car_Sedan,Pedestrian] [--preview DIR]

It writes one FBX per model to Assets/Models/Traffic (--out to change). Then in Unity run
Tools → 交通 → 只重做車輛與行人模型（不動場景）, which builds the prefabs in Assets/Prefabs/Traffic from these files.
--preview DIR also renders each model (front, rear, side and the far LOD) to PNGs there, to check them.

The modules: tm_core (building blocks, export), tm_people (pedestrians and riders), tm_vehicles (cars, two-wheelers).
Each FBX holds the model's parts with the names TrafficBuilder looks for (Body, Wheel_0…, BrakeLights, BlinkLeft,
BlinkRight, Crank, ThighL…, or for the pedestrian Torso, LegL…, HairLong and Joint_… markers), each part also as
"<name>_Far" for the LOD group.
"""
import bpy, sys, os, time, argparse
sys.dont_write_bytecode = True   # no __pycache__ next to the scripts

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import importlib
import tm_core, tm_people, tm_vehicles
for m in (tm_core, tm_people, tm_vehicles): importlib.reload(m)
import tm_courier
from tm_core import CTX, STATS, setup_materials, export, preview, clear_collection

MODELS = {
    'Car_Sedan': lambda: tm_vehicles.build_car('sedan'),
    'Car_Taxi': lambda: tm_vehicles.build_car('taxi'),
    'Car_SUV': lambda: tm_vehicles.build_car('suv'),
    'Truck_Light': tm_vehicles.build_truck,
    'Scooter_Rider': tm_vehicles.build_scooter,
    'Bicycle_Rider': tm_vehicles.build_bicycle,
    'EBike_Rider': tm_vehicles.build_ebike,
    'Pedestrian': tm_people.build_pedestrian,
    'Courier': tm_courier.build_courier,
    'ParkedScooter': tm_courier.build_parked,
}
PREVIEW_PAINT = {'Car_Taxi': (.96, .76, .05, 1), 'Scooter_Rider': (.70, .14, .16, 1), 'Bicycle_Rider': (.17, .36, .62, 1),
                 'EBike_Rider': (.62, .83, .75, 1)}

def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument('--only', default='')
    ap.add_argument('--out', default='Assets/Models/Traffic')
    ap.add_argument('--preview', default='')
    ap.add_argument('--no-export', action='store_true')
    args = ap.parse_args(argv)
    names = [n for n in args.only.split(',') if n] or list(MODELS)
    for n in names:
        if n not in MODELS: raise SystemExit(f'unknown model {n}; known: {", ".join(MODELS)}')

    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    CTX['scratch'] = bpy.data.collections.new('Scratch'); sc.collection.children.link(CTX['scratch'])
    setup_materials()
    for n in names:
        t = time.time()
        STATS.clear()
        CTX['export'] = bpy.data.collections.new(n); sc.collection.children.link(CTX['export'])
        MODELS[n]()
        if not args.no_export:
            export(os.path.join(args.out, n + '.fbx'))
        if args.preview:
            os.makedirs(args.preview, exist_ok=True)
            preview(n, args.preview, PREVIEW_PAINT.get(n, (.86, .86, .83, 1)))
        near = sum(v for k, v in STATS.items() if not k.endswith('_Far'))
        far = sum(v for k, v in STATS.items() if k.endswith('_Far'))
        print(f'MODEL {n}: near {near} tris, far {far} tris, {time.time() - t:.1f}s  ' +
              ', '.join(f'{k}={v}' for k, v in STATS.items()))
        clear_collection(CTX['export'])
        bpy.data.collections.remove(CTX['export'])
    print('DONE')

main()
