namespace Chico.Pet
{
    /// <summary>跟她說話：關鍵字 → (回答, 要做的動作)。開朗、三句不離甜點。</summary>
    public static class Talk
    {
        static readonly (string[] keys, string act, string reply)[] Rules =
        {
            (new[] { "巧克力" }, null, "薄荷巧克力！跟我的頭髮一樣顏色～"),
            (new[] { "布丁" }, null, "布丁搖搖晃晃的好可愛～"),
            (new[] { "冰淇淋" }, null, "冰淇淋！我要三球！"),
            (new[] { "馬卡龍" }, "eat", "馬卡龍！最愛了～"),
            (new[] { "蛋糕" }, "eat", "蛋糕！要草莓的那種～"),
            (new[] { "餅乾" }, "eat", "剛烤好的餅乾最香了！"),
            (new[] { "吃", "餓", "糖", "點心", "飯", "甜" }, "eat", "點心時間～開動囉！"),
            (new[] { "洗", "澡", "髒" }, "bath", "泡泡澡時間～把糖霜洗掉！"),
            (new[] { "醒", "起床" }, "wake", "早安！早餐要吃鬆餅！"),
            (new[] { "睡", "累", "晚安", "休息" }, "sleep", "晚安～夢裡也要吃蛋糕！"),
            (new[] { "爬", "窗" }, "climb", "看我爬上去！"),
            (new[] { "下來" }, "jump_down", "跳囉～！"),
            (new[] { "跳舞", "舞" }, "dance", "一起跳舞吧～♪"),
            (new[] { "跳" }, "bounce", "蹦蹦跳跳～像果凍一樣！"),
            (new[] { "翻" }, "frontflip", "看我翻一圈！"),
            (new[] { "轉" }, "spin", "轉圈圈～像棒棒糖！"),
            (new[] { "零食", "扔", "丟" }, "plant", "請你吃點心！"),
            (new[] { "吊" }, "hang", "倒過來看世界～"),
            (new[] { "拋", "高高" }, "toss", "小狸貓飛高高～"),
            (new[] { "狸貓", "玩偶", "娃娃", "抱" }, "plush", "小狸貓抱抱！"),
            (new[] { "星星", "接" }, "stars", "一起接點心！"),
            (new[] { "願", "許願", "流星", "祈禱" }, "wish", "我要許願！"),
            (new[] { "換裝", "衣服", "穿" }, "outfit", "換衣服囉～"),
            (new[] { "泡泡", "射擊", "遊戲", "玩" }, "game", "來射泡泡吧！"),
            (new[] { "走", "散步" }, "walk", "去散步～順便找點心！"),
            (new[] { "跌", "摔" }, "trip", "才、才不會跌倒呢！"),
            (new[] { "早安", "你好", "嗨", "哈囉", "hi", "hello" }, null, "嗨嗨～你好呀！要吃糖嗎？"),
            (new[] { "喜歡", "愛" }, null, "我也最喜歡你了！跟喜歡蛋糕一樣喜歡！"),
            (new[] { "名字", "你是誰", "叫什麼" }, null, "我是 Chico！最喜歡甜點了～"),
            (new[] { "Chico", "chico" }, null, "有！叫我嗎？有點心嗎？"),
            (new[] { "謝謝" }, null, "不客氣～請你吃顆糖！"),
            (new[] { "甜點屋", "小屋", "家" }, null, "我家是檸檬起司做的喔～屋頂是藍綠糖霜！"),
        };

        public static (string reply, string act) Respond(string text, System.Random rng)
        {
            string t = text.ToLowerInvariant();
            foreach (var (keys, act, reply) in Rules)
                foreach (var k in keys)
                    if (t.Contains(k)) return (reply, act);
            var chat = PetBrain.Lines["chat"];
            return (chat[rng.Next(chat.Length)], null);
        }
    }
}
