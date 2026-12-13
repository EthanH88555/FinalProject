"""Delivery scooter, rider and parked scooter. Coordinates in metres, +Z forward.
The wheels, steering head, brake levers, hands and limb meshes have local pivots.
The instrument face and light switches are retained on the Unity rig.
"""
from tm_core import *
from tm_vehicles import scooter_body, SC_WHEEL_F, SC_WHEEL_R, cast_wheel
from tm_people import shoe, limb

WHITE, BLACK, METAL, ORANGE = P, A(TIRE), A(CHROME), O(SHIRT)
JEANS, ARMOUR, CLOTH, MIRROR = O(PANTS), O(BAG), O(HAIR), O(SKIN)
MATERIALS = {WHITE:'ScooterPearl', BLACK:'ScooterGraphite', METAL:'ScooterBrushed',
             ORANGE:'RiderJacket', JEANS:'ScooterDenim', ARMOUR:'RiderJacketTrim',
             CLOTH:'RiderGlove', MIRROR:'BikeMirror', O(VISOR):'ScooterSmoke',
             O(SHOES):'ScooterSaddle', O(HELMET):'RiderJacketReflective',
             A(AMBER):'ScooterVermilion', A(SEAT):'ScooterSaddle',
             A(ALLOY):'ScooterTitanium', A(LENS):'ScooterIvory'}

def emit(name, mesh, pivot=(0,0,0)):
    finish(name,mesh,pivot,sharp=48,materials=MATERIALS)
    mesh.free()

def form(dst, sections, tag, vertical=False, power=3, levels=1):
    """Loft a subdivision cage along Y or Z. Sections: station, width radius, min, max."""
    cage=bmesh.new()
    rings=[]
    for d,w,lo,hi in sections:
        xy=superellipse(0,(lo+hi)*.5,w,(hi-lo)*.5,20,power)
        rings.append([V(x,d,y) if vertical else V(x,y,d) for x,y in xy])
    loft(cage,rings,lambda i,j:tag)
    sm=subdivide(cage,levels)
    add_bm(dst,sm)
    sm.free()
    cage.free()

def build_parked():
    # Single, inexpensive mesh for the rows of unoccupied scooters.
    body,surface,lights=scooter_body(False)
    for hub in (SC_WHEEL_F,SC_WHEEL_R):
        wheel=cast_wheel(.21,.11,1,False)
        add_bm(body,wheel,Matrix.Translation(hub))
        wheel.free()
    tube(body,[(-.08,.26,-.21),(-.196,.012,-.32)],.012,A(FRAME),6)
    rbox(body,(-.196,.009,-.32),(.027,.009,.035),.004,A(TRIM),seg=1)
    finish('StreetScooter',body)
    marker('Axle',SC_WHEEL_F)
    for bm in lights.values(): bm.free()
    surface.bm.free()
    body.free()

def chassis():
    b=bmesh.new()
    form(b,[(-.95,.105,.595,.704),(-.91,.18,.55,.741),(-.72,.21,.444,.747),
            (-.54,.221,.39,.75),(-.215,.214,.313,.754),(-.052,.18,.28,.711),
            (.037,.151,.278,.643),(.077,.124,.3,.49)],WHITE)
    form(b,[(-.792,.08,.71,.82),(-.732,.177,.72,.864),(-.525,.189,.734,.89),
            (-.446,.18,.731,.867),(-.386,.175,.717,.81),(-.237,.164,.71,.81),
            (-.103,.137,.69,.827),(.033,.129,.644,.823),(.068,.069,.653,.77)],A(SEAT),power=3.8)
    # Wrap-around leg shield and inset inner glove compartment.
    form(b,[(.267,.179,.304,.488),(.322,.206,.292,.546),(.525,.225,.35,.619),
            (.772,.254,.382,.638),(.895,.214,.348,.571),(.958,.135,.361,.545),
            (.979,.081,.38,.476)],WHITE,True)
    form(b,[(.317,.159,.277,.406),(.538,.193,.318,.451),(.778,.225,.338,.505),
            (.899,.186,.325,.462),(.954,.09,.347,.47)],BLACK,True)
    rbox(b,(0,.292,.164),(.215,.044,.287),.039,BLACK,seg=4)
    for s in (-1,1):
        for i in range(6):
            tube(b,[(s*(.058+i*.024),.336,.012),(s*(.058+i*.024),.336,.333)],.003,A(ALLOY),6)
        rbox(b,(s*.117,.722,.342),(.071,.082,.012),.009,ARMOUR,rot_x(-5),3)
        rbox(b,(s*.117,.773,.323),(.024,.005,.007),.004,METAL)
        tube(b,[(s*.195,.76,-.49),(s*.207,.797,-.684),(s*.172,.822,-.93)],.014,METAL,10,sub=3)
        tube(b,[(s*.173,.657,-.882),(s*.21,.614,-.704),(s*.218,.523,-.43),(s*.186,.389,-.09)],
             [.009,.021,.025,.004],A(ALLOY),8,sub=3)
        tube(b,[(s*.19,.679,-.836),(s*.211,.645,-.707),(s*.219,.571,-.44)],.004,A(AMBER),6,sub=3)
        # Dark chevron strips flank the nose.
        tube(b,[(s*.064,.518,.602),(s*.147,.689,.607),(s*.182,.838,.56)],
             [.005,.025,.009],BLACK,10,sub=3)
    form(b,[(.524,.034,.565,.624),(.68,.097,.562,.651),(.79,.105,.556,.626),
            (.905,.044,.529,.569)],A(ALLOY),True)
    for i in range(4):
        rbox(b,(0,.655+.02*i,.647),(.058,.004,.007),.003,BLACK)
    rbox(b,(-.133,.29,-.44),(.072,.103,.296),.063,A(ALLOY),rot_x(12),4)
    tube(b,[(.121,.225,-.2),(.162,.19,-.397),(.178,.333,-.817)], [.022,.043,.066],BLACK,16)
    tube(b,[(.18,.331,-.812),(.18,.35,-.882)],.035,A(ALLOY),18)
    rbox(b,(.236,.279,-.635),(.014,.05,.17),.013,METAL,rot_x(18),3)
    for z in (-.53,-.742):
        tube(b,[(.248,.28-(z+.635)*.31,z),(.253,.28-(z+.635)*.31,z)],.008,BLACK,8)
    emit('PearlFairing',b)

def wheel():
    b=bmesh.new()
    def ring(profile,tag):
        faces,_=revolve_x(b,profile,tag,48,closed_loop=True)
        fix_normals_closed(b,faces)
    ring([(.145,-.046),(.195,-.057),(.221,-.048),(.237,-.026),(.24,0),
          (.237,.026),(.221,.048),(.195,.057),(.145,.046)],BLACK)
    ring([(.129,-.043),(.153,-.047),(.153,.047),(.129,.043)],A(ALLOY))
    ring([(.073,.047),(.106,.047),(.106,.051),(.073,.051)],METAL)
    tube(b,[(-.072,0,0),(.072,0,0)],.036,A(ALLOY),18)
    for i in range(36):
        rot=rot_x(i*10)
        for s in (-1,1):
            tube(b,[rot@V(s*.023,.237,0),rot@V(s*.047,.221,s*.014)],.002,A(ALLOY),4)
        tube(b,[rot@V(.051,.098,0),rot@V(.052,.098,0)],.0036,BLACK,6)
        if i%6==0:
            tube(b,[(0,0,0),rot@V(0,.109,.017),rot@V(0,.131,.026)], [.019,.012,.008],A(ALLOY),8)
            tube(b,[rot@V(.047,.023,0),rot@V(.049,.078,0)],.008,METAL,7)
    emit('CastWheel',b)

def cockpit():
    b=bmesh.new()
    form(b,[(.295,.115,.977,1.09),(.322,.229,.974,1.116),(.404,.276,.97,1.137),
            (.497,.285,.966,1.114),(.572,.217,.988,1.099),(.58,.122,.983,1.099)],WHITE,power=3.4)
    rbox(b,(0,1.029,.579),(.123,.049,.012),.01,BLACK)
    rbox(b,(0,1.035,.337),(.161,.055,.039),.032,BLACK,rot_x(-12),3)
    rbox(b,(0,.961,.363),(.082,.061,.04),.036,ARMOUR)
    for r,z,mat in [(.029,.318,METAL),(.022,.314,BLACK)]:
        tube(b,[(0,.968,z),(0,.968,z+.01)],r,mat,20)
    rbox(b,(0,.968,.313),(.01,.002,.001),0,METAL)
    arc=[(0,.24+.28*math.cos(a*.1),.66+.28*math.sin(a*.1)) for a in range(-8,11)]
    tube(b,arc,.084,WHITE,18,ry=.022,twist_ref=V(1,0,0))
    for s,key in [(-1,'L'),(1,'R')]:
        tube(b,[(s*.079,.24,.66),(s*.079,.451,.602)],.026,A(ALLOY),14)
        tube(b,[(s*.079,.451,.602),(s*.074,.739,.523)],.019,METAL,14)
        tube(b,[(s*.211,1.076,.449),(s*.235,1.198,.46),(s*.255,1.222,.459),(s*.316,1.275,.46)],.008,A(ALLOY),10,sub=3)
        tube(b,[(s*.21,1.071,.449),(s*.222,1.134,.455)],[.02,.011],BLACK,12)
        # Bevelled asymmetric mirror with recessed glass.
        for w,h,z,r,mat in [(.085,.048,.468,.025,BLACK),(.077,.041,.446,.009,METAL),(.075,.039,.444,.009,MIRROR)]:
            rbox(b,(s*.321,1.279,z),(w,h,r),r*.96,mat,rot_z(s*7)@rot_y(-s*6),4)
        for i in range(3):
            rbox(b,(s*(.177+.018*i),1.047,.309+i*.004),(.004,.017,.009),.003,BLACK,rot_z(s*14))
        rbox(b,(s*.293,1.06,.411),(.039,.041,.045),.02,BLACK,seg=4)
        rbox(b,(s*.293,1.073,.366),(.018,.01,.007),.004,A(AMBER) if s>0 else A(ALLOY))
        rbox(b,(s*.293,1.048,.366),(.014,.006,.005),.004,METAL)
        tube(b,[(s*.454,1.06,.41),(s*.472,1.06,.41)],.022,A(ALLOY),16)
        tube(b,[(s*.31,1.082,.434),(s*.255,1.093,.503),(s*.177,1.039,.543)],.006,BLACK,6,sub=3)
        lever=bmesh.new()
        pivot=V(s*.291,1.066,.447)
        end=V(s*.455,1.061,.461)
        tube(lever,[pivot,(s*.327,1.074,.485),(s*.378,1.072,.478),end],[.01,.008,.006,.006],METAL,10,sub=3)
        ellipsoid(lever,end,(.01,.01,.01),METAL)
        emit('Brake'+key,lever,pivot)
    emit('Cockpit',b,(0,0,.62))

def box():
    b=bmesh.new()
    rbox(b,(0,.209,0),(.229,.202,.208),.021,ORANGE,seg=4)
    rbox(b,(0,.404,0),(.235,.043,.215),.024,ORANGE,seg=4)
    for y,h,mat in [(.02,.016,BLACK),(.207,.021,O(HELMET)),(.371,.009,BLACK)]:
        rbox(b,(0,y,0),(.233,h,.212),.008,mat)
    for s in (-1,1):
        rbox(b,(s*.16,.2,0),(.018,.188,.214),.007,BLACK)
        rbox(b,(s*.16,.259,-.218),(.025,.037,.01),.005,A(ALLOY))
        rbox(b,(s*.16,.259,-.226),(.016,.022,.005),.004,BLACK)
        rbox(b,(s*.233,.258,0),(.006,.064,.096),.005,ARMOUR)
        for z in (-.17,.17):
            tube(b,[(s*.226,.02,z),(s*.226,.373,z)],.006,BLACK,6)
    tube(b,[(-.093,.434,0),(-.083,.469,0),(.083,.469,0),(.093,.434,0)],.012,BLACK,10,sub=2)
    emit('InsulatedBag',b)

def courier():
    b=bmesh.new()
    for s in (-1,1):
        hip=V(.093*s,.907,-.279)
        knee=V(.152*s,.746,.14)
        ankle=V(.153*s,.443,.1)
        leg=limb([hip,hip.lerp(knee,.27),hip.lerp(knee,.88),knee,knee.lerp(ankle,.33),knee.lerp(ankle,.91),ankle],
                 [(.098,.094),(.095,.088),(.071,.074),(.073,.074),(.064,.074),(.046,.047),(.051,.051)],[(0,JEANS)],2)
        add_bm(b,leg)
        leg.free()
        ellipsoid(b,knee,(.069,.073,.076),JEANS,seg=16)
        tube(b,[knee.lerp(ankle,.912),ankle],.054,ARMOUR,14)
        shoe(b,ankle,(0,0,1),1)
    ellipsoid(b,(0,.905,-.304),(.172,.107,.151),JEANS,seg=20)
    emit('Courier',b)
    b=bmesh.new()
    form(b,[(.906,.152,-.419,-.169),(.954,.18,-.439,-.155),(.989,.167,-.425,-.145),
            (1.021,.179,-.439,-.159),(1.066,.16,-.418,-.166),(1.201,.19,-.402,-.118),
            (1.247,.207,-.381,-.142),(1.28,.192,-.375,-.153),(1.31,.126,-.364,-.19),
            (1.325,.08,-.348,-.203)],ORANGE,True,2.5,2)
    tube(b,[(0,1.28,-.273),(0,1.389,-.293)],[.09,.071],BLACK,24)
    for y,w,d,cz,mat in [(.943,.171,.145,-.294,ARMOUR),(1.173,.187,.145,-.264,O(HELMET))]:
        form(b,[(y-.021,w,cz-d,cz+d),(y,w+.002,cz-d,cz+d),(y+.021,w,cz-d,cz+d)],mat,True)
    tube(b,[(0,.953,-.148),(0,1.048,-.146),(0,1.216,-.121),(0,1.295,-.174)],.006,ARMOUR,8,sub=4)
    for s in (-1,1):
        tube(b,[(s*.081,1.274,-.343),(s*.18,1.261,-.323),(s*.175,1.201,-.18)],.007,ARMOUR,6,sub=3)
        tube(b,[(s*.068,1.004,-.16),(s*.139,1.082,-.19)],.006,BLACK,6)
    emit('CourierJacket',b,(0,.916,-.29))
    b=bmesh.new()
    form(b,[(1.34,.094,-.388,-.12),(1.367,.13,-.442,-.089),(1.417,.147,-.465,-.105),
            (1.549,.156,-.453,-.117),(1.601,.135,-.416,-.145),(1.654,.084,-.382,-.215),
            (1.663,.034,-.341,-.254)],WHITE,True,2.4,2)
    for mat,y,z,w,h,d in [(BLACK,1.49,-.202,.157,.099,.131),(O(VISOR),1.49,-.194,.158,.089,.13)]:
        ellipsoid(b,(0,y,z),(w,h,d),mat,rot_x(6),32,16)
    for s in (-1,1):
        tube(b,[(s*.149,1.48,-.226),(s*.163,1.48,-.226)],.023,A(ALLOY),16)
        tube(b,[(s*.163,1.48,-.226),(s*.165,1.48,-.226)],.012,BLACK,12)
        surf=Surface(b)
        strip(b,surf,[(s*.064,y,z) for y,z in [(1.607,-.16),(1.66,-.228),(1.675,-.298),(1.65,-.373),(1.584,-.455),(1.49,-.465)]],.019,ORANGE,.003)
        surf.bm.free()
    rbox(b,(0,1.38,-.088),(.045,.012,.011),.009,BLACK)
    emit('FullFaceHelmet',b,(0,1.343,-.28))

def sleeves():
    # Unit lengths follow the two-bone rig (0.366 m per segment).
    for upper in (True,False):
        b=bmesh.new()
        profile=([(0,.063),(.058,.068),(.118,.065),(.18,.06),(.25,.056),(.308,.055),(.348,.059),(.367,.053)]
                 if upper else [(0,.054),(.06,.056),(.144,.054),(.184,.05),(.22,.049),(.3,.045),(.324,.043)])
        rows=[(y,r,-r*.98,r*.98) for y,r in profile]
        form(b,rows,ORANGE,True,2.3,2)
        ellipsoid(b,(0,0,0),(.064,.061,.064) if upper else (.054,.052,.054),ORANGE,seg=20,rings=12)
        y=.185 if upper else .191
        radius=.062 if upper else .052
        for off,w,mat in [(-.006,.006,ARMOUR),(0,.022,O(HELMET)),(.022,.005,ARMOUR)]:
            tube(b,[(0,y+off,0),(0,y+off+w,0)],[radius,radius-.001],mat,24)
        for i in range(5):
            y=(.272 if upper else .238)+i*.016
            r=(.057 if upper else .051)-i*(0 if upper else .00092)
            ellipsoid(b,(0,y,0),(r,.014,r),ORANGE,rot_x(9 if i%2 else -7)@rot_z(i*4-9),20,9)
        if not upper:
            tube(b,[(0,.31,0),(0,.365,0)],[.047,.039],ARMOUR,22)
            for i in range(7):
                y=.318+i*.005
                tube(b,[(0,y,0),(0,y+.002,0)],.0467-.0007*i,CLOTH,22)
        emit('UpperSleeve' if upper else 'ForeSleeve',b)

def gloves():
    for s,key in [(-1,'L'),(1,'R')]:
        b=bmesh.new()
        rbox(b,(0,.027,-.043),(.042,.022,.044),.019,CLOTH,rot_x(-13),4)
        tube(b,[(0,.027,-.052),(0,.025,-.081),(-s*.009,.023,-.103)],[.034,.037,.041],CLOTH,18)
        for i,x in enumerate((-.03,-.01,.01,.029)):
            r=(.0103,.0106,.0102,.0092)[i]
            fingers=[(x*s,y,z) for y,z in [(.038,-.031),(.035,-.009),(.026,.017),(.005,.031),(-.017,.025),(-.026,.009)]]
            tube(b,fingers,[r*1.12,r*1.13,r,r,r*.91,r*.86],CLOTH,10,sub=3)
            ellipsoid(b,fingers[-1],(r,r,r),CLOTH)
            rbox(b,(x*s,.049,-.023),(r*.9,.008,.016),.006,ARMOUR,rot_x(-14),3)
            rbox(b,(x*s,.057,-.025),(.005,.001,.001),.0005,O(HELMET))
            for j in range(2):
                tube(b,[(s*x-.007,.044-j*.003,-.005+j*.008),(s*x+.007,.044-j*.003,-.005+j*.008)],.0018,ARMOUR,6)
        tube(b,[(-s*.027,.016,-.059),(-s*.045,.004,-.039),(-s*.045,-.026,-.013),(-s*.027,-.034,.008)],
             [.018,.014,.012,.01],CLOTH,10,sub=3)
        rbox(b,(0,.061,-.077),(.034,.005,.012),.004,ARMOUR)
        rbox(b,(s*.019,.066,-.077),(.009,.001,.004),.0008,ORANGE)
        emit('Glove'+key,b)

def build_courier():
    chassis()
    wheel()
    cockpit()
    courier()
    sleeves()
    gloves()
    box()
