void builtSurface(inout vec3 color,inout float roughness) {
    if(surface==SURFACE_Timber || surface==SURFACE_Cladding) {
        vec2 board=vec2(modelPoint.x,modelPoint.y+modelPoint.z*.87);
        float warp=filteredGrain(board*vec2(.8,2.1));
        float fibers=filteredGrain(board*vec2(4.,62.)+warp*1.9);
        float split=filteredGrain(board*vec2(1.7,28.)+fibers*.45);
        float scar=smoothstep(.22,.40,split+fibers*.25);
        color=mix(material,color,.55);
        float patina=filteredGrain(board*vec2(4.3,6.1)+warp);
        float pores=filteredGrain(board*vec2(24.,36.));
        float silver=smoothstep(-.12,.42,patina+.41*pores);
        color*=1.+.18*fibers-.21*scar+.54*patina+.36*pores;
        color=mix(color,vec3(.49,.435,.354),silver*.29);
        if(surface==SURFACE_Cladding) {
            float course=board.y/.195;
            float grainShift=grain(vec2(floor(course),3.7));
            float joint=abs(fract(course)-.5)*.195;
            float edge=lineCoverage(joint,.0045,fwidth(board.y));
            float bleach=filteredGrain(board*vec2(2.4,8.)+grainShift*13.);
            color=mix(color,vec3(.53,.47,.39),.11+.17*bleach);
            vec2 nail=vec2(fract(board.x/.88+grainShift*.09)-.5,fract(course)-.34)*vec2(.88,.195);
            float hole=lineCoverage(length(nail),.005,max(fwidth(board.x),fwidth(board.y)));
            color*=.89+.19*grainShift-edge*.39-hole*.48;
        }
        roughness=.87;
    } else if(surface==SURFACE_Masonry) {
        vec2 wall=vec2(modelPoint.x+modelPoint.z,modelPoint.y);
        vec2 course=wall*vec2(2.7,6.);
        course.x+=.5*mod(floor(course.y),2.);
        float aggregate=filteredGrain(wall*17.)+.55*filteredGrain(wall*48.);
        color*=1.+.23*(grain(floor(course))-.5)+.46*aggregate;
        roughness=.91;
    } else if(surface==SURFACE_RailHead) {
        float scratch=filteredGrain(vec2(modelPoint.x*164.,modelPoint.z*3.1));
        float shoulder=smoothstep(.48,.97,abs(localShape.x));
        color=mix(vec3(.69,.69,.65),vec3(.43,.33,.25),shoulder*.81)*(1.+scratch*.22);
        roughness=mix(.22,.67,shoulder);
    } else if(surface==SURFACE_CoachPanel || surface==SURFACE_Roofing) {
        vec3 anchored=world-vec3(0.,0.,lens.w);
        vec2 sheet=planarUV(anchored);
        float edgeDistance=abs(fract(sheet.x/.94+.5)-.5)*.94;
        float width=fwidth(sheet.x);
        float joint=lineCoverage(edgeDistance,.006,width);
        vec2 bolt=vec2(edgeDistance-.029,(fract(sheet.y/.19+.5)-.5)*.19);
        float pixel=max(width,fwidth(sheet.y));
        float rivet=lineCoverage(length(bolt),.014,pixel)*(1.-smoothstep(.012,.06,pixel));
        float stain=filteredGrain(sheet*vec2(14.,1.4));
        float pits=filteredGrain(sheet*37.)+.53*filteredGrain(sheet*9.);
        float oxide=smoothstep(.22,.61,pits+stain*.55+.21*exp(-edgeDistance*19.));
        color=mix(color*(1.+stain*.25+pits*.22),vec3(.43,.27,.15)*(1.+pits*.49),oxide*.85);
        color*=1.-joint*.40;
        color+=rivet*mix(vec3(-.045),vec3(.14,.12,.095),smoothstep(-.012,.011,bolt.y));
        roughness=mix(.48,.94,oxide);
    }
}
