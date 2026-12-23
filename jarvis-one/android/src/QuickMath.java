package in.omega.jarvis.one;

import java.math.BigInteger;
import java.util.regex.*;

final class QuickMath {
    static final Pattern EXP=Pattern.compile("(-?[0-9०-९]{1,12})\\s*([+×*/÷-])\\s*(-?[0-9०-९]{1,12})[?]?");
    static String routine(String input){
        String[] steps=input.trim().split("(?i)\\s+(?:फिर|उसके बाद|then)\\s+",-1);
        StringBuilder result=new StringBuilder();
        for(String raw:steps){
            String s=raw.replaceFirst("(?i)^(?:calculate|गणना करो|हिसाब करो)\\s+","").trim();
            String value=solve(s);
            if(value==null)return null;
            if(result.length()>0)result.append("\n");
            if(steps.length>1)result.append(s).append(" = ");
            result.append(value);
        }
        return result.toString();
    }
    static String solve(String s){
        Matcher units=Pattern.compile("([0-9०-९]{1,12})\\s*(km|kg|h|min)\\s+(to|in|में)\\s+(m|g|min|s)",Pattern.CASE_INSENSITIVE).matcher(s.trim());
        if(units.matches()){
            String pair=(units.group(2)+"/"+units.group(4)).toLowerCase(java.util.Locale.ROOT);
            long scale=pair.equals("km/m")||pair.equals("kg/g")?1000:pair.equals("h/min")||pair.equals("min/s")?60:pair.equals("h/s")?3600:0;
            if(scale>0)return new BigInteger(units.group(1)).multiply(BigInteger.valueOf(scale))+" "+units.group(4);
        }
        Matcher m=EXP.matcher(s.trim());
        if(!m.matches())return null;
        BigInteger a=new BigInteger(m.group(1)),b=new BigInteger(m.group(3));
        switch(m.group(2).charAt(0)){
            case '+':return a.add(b).toString();
            case '-':return a.subtract(b).toString();
            case '*':case '×':return a.multiply(b).toString();
            default:return b.signum()!=0&&a.remainder(b).signum()==0?a.divide(b).toString():null;
        }
    }
}
