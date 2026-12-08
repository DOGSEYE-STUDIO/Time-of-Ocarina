using System.Collections.Generic;
using UnityEngine;

public class Manada
{
    public List<EnemyBat> miembros = new List<EnemyBat>(); //murcielagos que van juntos
    public bool atacando;
    public Vector2 objetivo; //adonde va el grupo, lo decide el lider

    //Lider
    public EnemyBat Lider => miembros.Find(bat => !bat.estaAturdido); //el primero no aturdido

    //Juntar
    public static void Juntar(EnemyBat a, EnemyBat b)
    {
        if (a.manada != null && a.manada == b.manada) return; //ya van juntos

        Manada manada = a.manada; //usar la manada de alguno
        if (manada == null) manada = b.manada;
        if (manada == null) manada = new Manada(); //ninguno tiene, crear una

        List<EnemyBat> nuevos = new List<EnemyBat> { a, b };
        if (b.manada != null) nuevos.AddRange(b.manada.miembros); //traer tambien a los suyos

        foreach (EnemyBat bat in nuevos)
        {
            if (manada.miembros.Contains(bat)) continue; //ya esta dentro

            manada.miembros.Add(bat);
            bat.manada = manada;
        }

        if (manada.miembros.Count >= 3) manada.atacando = true; //3 o mas atacan
    }

    //Quitar
    public void Quitar(EnemyBat bat)
    {
        miembros.Remove(bat);
        bat.manada = null;

        if (miembros.Count == 1) //si queda uno ya no hay manada
        {
            miembros[0].manada = null;
            miembros.Clear();
        }
    }
}
